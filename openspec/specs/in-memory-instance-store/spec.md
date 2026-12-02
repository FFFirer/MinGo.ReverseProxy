# in-memory-instance-store Specification

## Purpose
TBD - created by archiving change improve-instance-management. Update Purpose after archive.
## Requirements
### Requirement: In-memory instance registration

The system SHALL allow gateway instances to be registered via:
- gRPC `ConfigReplication` stream connection (自动注册)
- REST API `POST /api/instances/register` (手动注册)

Each instance SHALL have a unique `InstanceId`. If not provided by the client, the system SHALL auto-generate one.

#### Scenario: Auto-register on gRPC connect
- **WHEN** a data plane establishes a `ConfigReplication` gRPC bidirectional stream
- **THEN** the system SHALL create a `GatewayInstance` record with status `Online`

#### Scenario: Manual register via REST API
- **WHEN** a client sends `POST /api/instances/register` with valid payload
- **THEN** the system SHALL return `201 Created` with the registered instance

#### Scenario: Auto-register with duplicate ID
- **WHEN** a data plane connects with a `data_plane_id` that already exists
- **THEN** the system SHALL update the existing instance's status to `Online` and refresh its heartbeat

### Requirement: Registration uses agent self-description

When a data plane registers via gRPC `ConfigReplication`, the system SHALL populate `Name`, `Version`, and `ListenerAddresses` from the subscription's `name`/`version`/`listener_addresses` fields, and `IpAddress` from the gRPC connection peer. Empty subscription fields SHALL fall back to `DataPlane-{id prefix}` (name) and `unknown` (version).

#### Scenario: Instance shows real agent metadata
- **WHEN** a data plane subscribes with `name: "home-1"`, `version: "1.2.3"`, `listener_addresses: ["http://+:8080"]`
- **THEN** the registered instance SHALL have those values instead of fabricated placeholders

### Requirement: In-memory heartbeat update

The system SHALL update instance metrics when receiving heartbeats via:
- gRPC `HeartbeatCollect` stream (实时更新)
- REST API `POST /api/instances/heartbeat` (手动更新)

Updated fields SHALL include: `LastHeartbeat`, `CpuUsage`, `MemoryUsage`, `TotalRequests`, `ErrorRequests`, `IsHealthy`.

#### Scenario: Heartbeat updates instance
- **WHEN** `HeartbeatCollectService` receives a `HeartbeatRequest` with `data_plane_id: "dp-abc123"`, `cpu_usage: 45.2`, `memory_usage: 62.1`
- **THEN** the instance with `InstanceId == "dp-abc123"` SHALL have `CpuUsage` set to `45.2`, `MemoryUsage` set to `62.1`, `LastHeartbeat` updated to current time

#### Scenario: Heartbeat for unknown instance
- **WHEN** `HeartbeatCollectService` receives a heartbeat for an unknown `data_plane_id`
- **THEN** the system SHALL NOT throw an error; it SHALL silently log and ignore

### Requirement: In-memory timeout detection

The system SHALL detect instances that have not sent heartbeats within 30 seconds and mark them as `HeartbeatTimeout`.

#### Scenario: Instance times out
- **WHEN** an instance's `LastHeartbeat` is more than 30 seconds ago
- **THEN** the instance's `Status` SHALL be returned as `HeartbeatTimeout` in `GetInstancesAsync()` response

### Requirement: Instance node declaration (Agent-side)

The system SHALL resolve an instance's node from the agent's declaration in the `ConfigSubscription.node_id` field (source: data plane `Agent:NodeId` config), NOT from any control-plane-side binding table. The declared value SHALL be the node's Key (human-readable business identifier, the node primary key). Declaration is replayed on every subscription, so it survives control plane restarts and does not depend on instance identity stability. The resolution SHALL have three states:

- 未声明 (`node_id` empty): instance `NodeId`/`NodeName` SHALL be empty and the connection SHALL receive no config (fail-closed);
- 已解析 (declared Key exists): instance `NodeId`/`NodeName` SHALL be the node's Key/Name and the connection SHALL be bound to that node;
- 未知节点 (declared Key does not exist): the instance record SHALL keep `NodeId = declared value` and `NodeName = null` (displayed as 节点不存在 danger badge), but the connection SHALL stay unbound (fail-closed) — in particular the control plane SHALL NOT push any snapshot, so tunnel routes SHALL NOT leak to such instances.

#### Scenario: Declaration applied on registration
- **WHEN** an instance subscribes with `node_id: "edge-1"` and a node with Key `edge-1` exists
- **THEN** the instance's `NodeId`/`NodeName` SHALL be `edge-1`/its name, and the control plane SHALL push a snapshot for that node

#### Scenario: Undeclared instance has empty node
- **WHEN** an instance subscribes without `node_id`
- **THEN** the instance's `NodeId`/`NodeName` SHALL be empty (displayed as 未声明) and no config SHALL be pushed

#### Scenario: Unknown declared node fails closed without tunnel leakage
- **WHEN** an instance subscribes with `node_id: "ghost"` and no node with that Key exists
- **THEN** the instance record SHALL show `NodeId: "ghost"` with empty name (节点不存在 badge)
- **AND** the control plane SHALL NOT push any snapshot (tunnel routes SHALL NOT be delivered)

#### Scenario: Declaration survives control plane restart
- **WHEN** the control plane restarts and an instance reconnects
- **THEN** the instance's node SHALL be resolved again from the declaration in the new subscription

### Requirement: In-memory instance query

The system SHALL provide query endpoints to retrieve instance information.

#### Scenario: List all instances
- **WHEN** a client sends `GET /api/instances`
- **THEN** the system SHALL return `GatewayInstanceListResponse` with accurate `TotalCount`, `OnlineCount`, `OfflineCount`, `HealthyCount`, `UnhealthyCount` and the full instance list

#### Scenario: List response carries declared node
- **WHEN** a client sends `GET /api/instances`
- **THEN** each item in the response list SHALL include its declared node Id and Name (empty when undeclared; name empty when the declared node does not exist)

#### Scenario: Get single instance
- **WHEN** a client sends `GET /api/instances/{id}`
- **THEN** the system SHALL return the matching instance, or `404` if not found

#### Scenario: Query instance runtime config
- **WHEN** a client sends `GET /api/instances/{id}/config`
- **THEN** the system SHALL return the data plane's current YARP runtime configuration (`routes` and `clusters`)
- **OR** return `503` if the instance is not connected
- **OR** return `404` if the instance does not exist

### Requirement: In-memory instance deletion

The system SHALL allow deleting instances from memory.

#### Scenario: Delete instance
- **WHEN** a client sends `DELETE /api/instances/{id}`
- **THEN** the system SHALL remove the instance from memory and return `204 No Content`

#### Scenario: Delete non-existent instance
- **WHEN** a client sends `DELETE /api/instances/{non-existent-id}`
- **THEN** the system SHALL return `404 Not Found`

### Requirement: Frontend instance display

The system SHALL display gateway instances in the management console with metrics.

#### Scenario: Display instance list
- **WHEN** a user navigates to the Instances page
- **THEN** the page SHALL display a table with columns: Name, Address, Status, CPU, Memory, Requests, Errors, Error Rate, Uptime, Last Heartbeat
- **AND** the page SHALL show summary cards with: Total, Online, Offline counts

#### Scenario: Delete instance from UI
- **WHEN** a user clicks the delete button on an instance row
- **THEN** the system SHALL send `DELETE /api/instances/{id}` and remove the instance from the list

#### Scenario: Empty instance list
- **WHEN** there are no registered instances
- **THEN** the page SHALL display "暂无实例" with a visual hint

#### Scenario: Display node column with three-state badges
- **WHEN** a user navigates to the Instances page
- **THEN** the table SHALL include an 接入节点 column with three states: 未声明 (empty declaration), the node name (resolved), and 节点不存在 (declared but unknown node, danger badge)
- **AND** the page SHALL provide a node filter (全部实例/未声明/each node); selecting a node SHALL show only instances declaring that node
- **AND** the page SHALL explain that instances declare their node via `Agent__NodeId` and undeclared instances receive no config


## REMOVED Requirements

### Requirement: Bind instance node via REST

The system SHALL expose `PUT /api/instances/{id}/node` accepting `{nodeId}` or `null` to unbind.

#### Scenario: Bind instance to a node
- **WHEN** a client sends `PUT /api/instances/home-1/node` with a valid `nodeId`
- **THEN** the system SHALL persist the binding and the instance list SHALL show the new node

#### Scenario: Unbind instance
- **WHEN** a client sends `PUT /api/instances/home-1/node` with `null`
- **THEN** the system SHALL remove the binding and the instance SHALL show as 未绑定

#### Scenario: Binding rejects unknown node or instance
- **WHEN** the `nodeId` does not exist or the instance does not exist
- **THEN** the system SHALL return `400` or `404` respectively and SHALL NOT change any binding

## MODIFIED Requirements

### Requirement: Instance node declaration (Agent-side)

The system SHALL resolve an instance's node from the agent's declaration in the `ConfigSubscription.node_id` field (source: data plane `Agent:NodeId` config), NOT from any control-plane-side binding table. Declaration is replayed on every subscription, so it survives control plane restarts and does not depend on instance identity stability. The resolution SHALL have three states:

- 未声明 (`node_id` empty): instance `NodeId`/`NodeName` SHALL be empty and the connection SHALL receive no config (fail-closed);
- 已解析 (declared node exists): instance `NodeId`/`NodeName` SHALL be the node's Id/Name and the connection SHALL be bound to that node;
- 未知节点 (declared node does not exist): the instance record SHALL keep `NodeId = declared value` and `NodeName = null` (displayed as 节点不存在 danger badge), but the connection SHALL stay unbound (fail-closed) — in particular the control plane SHALL NOT push any snapshot, so tunnel routes SHALL NOT leak to such instances.

#### Scenario: Declaration applied on registration
- **WHEN** an instance subscribes with `node_id: "edge-1"` and node `edge-1` exists
- **THEN** the instance's `NodeId`/`NodeName` SHALL be `edge-1`/its name, and the control plane SHALL push a snapshot for that node

#### Scenario: Undeclared instance has empty node
- **WHEN** an instance subscribes without `node_id`
- **THEN** the instance's `NodeId`/`NodeName` SHALL be empty (displayed as 未声明) and no config SHALL be pushed

#### Scenario: Unknown declared node fails closed without tunnel leakage
- **WHEN** an instance subscribes with `node_id: "ghost"` and no such node exists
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

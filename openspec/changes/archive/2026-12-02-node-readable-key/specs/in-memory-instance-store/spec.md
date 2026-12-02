# in-memory-instance-store Delta

## MODIFIED Requirements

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

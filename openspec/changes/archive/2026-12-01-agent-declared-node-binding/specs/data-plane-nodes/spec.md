## MODIFIED Requirements

### Requirement: Data plane nodes as managed channels

The system SHALL persist data plane nodes (Id, Name, timestamps) in the database and expose CRUD endpoints under `/api/data-plane-nodes`. The node list SHALL include per-node registered and online instance counts aggregated from the in-memory instance registry by declared node Id. A default node with Id `default` SHALL exist (created by migration and ensured at startup).

#### Scenario: Default node exists
- **WHEN** the control plane starts on a fresh or migrated database
- **THEN** a node with Id `default` and name 默认节点 SHALL exist

#### Scenario: Create a node
- **WHEN** a client sends `POST /api/data-plane-nodes` with a name
- **THEN** the system SHALL create the node and return it with its Id

#### Scenario: List nodes with instance counts
- **WHEN** a client sends `GET /api/data-plane-nodes`
- **THEN** the system SHALL return every node with its total and online instance counts (instances declaring that node; undeclared instances and instances declaring unknown nodes SHALL NOT be counted against any node)

#### Scenario: Rename a node
- **WHEN** a client sends `PUT /api/data-plane-nodes/{id}` with a new name
- **THEN** routes referencing `node:{id}` SHALL keep working (reference is by Id, not name)

#### Scenario: Delete an unused node
- **WHEN** a client sends `DELETE /api/data-plane-nodes/{id}` and no route references it
- **THEN** the system SHALL delete the node; instances declaring it SHALL resolve to the unknown-node state (fail-closed, no config pushed)

#### Scenario: Delete the default node is refused
- **WHEN** a client sends `DELETE /api/data-plane-nodes/default`
- **THEN** the system SHALL return `400` and SHALL NOT delete the node

#### Scenario: Delete a referenced node is refused
- **WHEN** a client sends `DELETE /api/data-plane-nodes/{id}` and routes reference `node:{id}`
- **THEN** the system SHALL return `409` with the referencing route names and SHALL NOT delete the node

### Requirement: Route channel validation

When saving a route, the system SHALL validate its `ConnectionId`: `node:<id>` SHALL reference an existing node, tunnel IDs SHALL reference an existing tunnel. Invalid channels SHALL be rejected with `400`. The legacy `local` channel SHALL no longer exist (migrated to `node:default`).

#### Scenario: Route saved with unknown node channel
- **WHEN** a client saves a route with `ConnectionId: "node:missing"`
- **THEN** the system SHALL return `400` and SHALL NOT save the route

#### Scenario: Route saved with valid node channel
- **WHEN** a client saves a route with `ConnectionId: "node:{existing-id}"`
- **THEN** the system SHALL save the route and it SHALL be delivered only to data planes declaring that node

## REMOVED Requirements

### Requirement: Nodes maintained from both console pages

The node channel SHALL be maintainable from the 接入通道 page (list/add/rename/delete with member counts) and from the 实例管理 page (inline create and per-row binding), both operating on the same endpoints and data.

#### Scenario: Connections page shows node channels
- **WHEN** a user opens the 接入通道 page
- **THEN** the page SHALL list data plane node channels alongside Cloudflare tunnel channels, with member counts and add/rename/delete actions; the default node SHALL be marked 默认 and its delete action disabled

#### Scenario: Instances page creates and binds nodes
- **WHEN** a user binds an instance from the Instances page or creates a node inline
- **THEN** the change SHALL be visible on the 接入通道 page immediately (same persisted data)

## ADDED Requirements

### Requirement: Nodes maintained from the connections page

The node channel SHALL be maintainable from the 接入通道 page (list/add/rename/delete with member counts). Instance node membership is declared by the agent (`Agent__NodeId`), not assigned from the console; the 实例管理 page displays the declared node with three-state badges.

#### Scenario: Connections page shows node channels
- **WHEN** a user opens the 接入通道 page
- **THEN** the page SHALL list data plane node channels alongside Cloudflare tunnel channels, with member counts and add/rename/delete actions; the default node SHALL be marked 默认 and its delete action disabled

#### Scenario: Instances page displays declared nodes
- **WHEN** a user opens the 实例管理 page
- **THEN** the page SHALL show each instance's declared node (未声明 / node name / 节点不存在 badge) and SHALL NOT offer inline binding actions

# data-plane-nodes Specification

## Purpose

数据面节点作为落库的接入通道资产：节点的增删改查、默认节点保障、实例节点声明（Agent 侧配置，控制面收集），以及路由通道校验与路由表单的通道选择口径。

## Requirements

### Requirement: Data plane nodes as managed channels

The system SHALL persist data plane nodes (Key, Id, Name, timestamps) in the database and expose CRUD endpoints under `/api/data-plane-nodes`. `Key` is the human-readable business identifier and the primary key: the reference value for route channels (`node:<Key>`) and for agent declarations (`Agent__NodeId`), immutable after creation. `Id` is an internal GUID identifier (unique index, not the primary key) that survives renames and does not participate in any reference. The node list SHALL include per-node registered and online instance counts. A default node with Key `default` SHALL exist (created by migration and ensured at startup).

#### Scenario: Default node exists
- **WHEN** the control plane starts on a fresh or migrated database
- **THEN** a node with Key `default` and name 默认节点 SHALL exist

#### Scenario: Create a node
- **WHEN** a client sends `POST /api/data-plane-nodes` with a key and a name
- **THEN** the system SHALL create the node with a generated GUID Id and return it with its Key, Id and name

#### Scenario: Create a node with a duplicate key
- **WHEN** a client sends `POST /api/data-plane-nodes` with a key that already exists
- **THEN** the system SHALL return `409` and SHALL NOT create a second node

#### Scenario: Create a node with an invalid key
- **WHEN** a client sends `POST /api/data-plane-nodes` with an empty key or a key containing whitespace or `/`
- **THEN** the system SHALL return `400` and SHALL NOT create the node

#### Scenario: List nodes with instance counts
- **WHEN** a client sends `GET /api/data-plane-nodes`
- **THEN** the system SHALL return every node with its Key, Id, name and its total and online instance counts

#### Scenario: Rename a node
- **WHEN** a client sends `PUT /api/data-plane-nodes/{key}` with a new name
- **THEN** routes referencing `node:{key}` and instances declaring that key SHALL keep working (reference is by Key, not name)

#### Scenario: Delete an unused node
- **WHEN** a client sends `DELETE /api/data-plane-nodes/{key}` and no route references it
- **THEN** the system SHALL delete the node; instances declaring it SHALL resolve to the unknown-node state (fail-closed, no config pushed)

#### Scenario: Delete the default node is refused
- **WHEN** a client sends `DELETE /api/data-plane-nodes/default`
- **THEN** the system SHALL return `400` and SHALL NOT delete the node

#### Scenario: Delete a referenced node is refused
- **WHEN** a client sends `DELETE /api/data-plane-nodes/{key}` and routes reference `node:{key}`
- **THEN** the system SHALL return `409` with the referencing route names and SHALL NOT delete the node

### Requirement: Node key backfill on upgrade

When upgrading a database created before node keys existed, the migration SHALL backfill `Key` for every existing row so that switching the primary key to `Key` succeeds without data loss: non-default rows SHALL derive Key from Name (duplicate names get `-1`/`-2` suffixes in insertion order), the default row (Id `default`) SHALL get Key `default`, routes referencing `node:<old Id>` SHALL be rewritten to `node:<Key>` (the `node:default` form and orphan references SHALL stay untouched), and the default row's Id SHALL be normalized to a fixed GUID.

#### Scenario: Upgrade rewrites node references
- **WHEN** a database with GUID-id nodes (Id = GUID, Name = 华东) and routes referencing `node:<GUID>` is migrated
- **THEN** the nodes SHALL have Key 华东 (or a dedup-suffixed key for duplicate names), the routes SHALL reference `node:华东`, and the default node SHALL keep Key `default`

#### Scenario: Upgrade leaves orphan references untouched
- **WHEN** a route references `node:<GUID>` of a node that no longer exists
- **THEN** the route's ConnectionId SHALL stay unchanged

### Requirement: Nodes maintained from the connections page

The node channel SHALL be maintainable from the 接入通道 page (list with a Key column, add with key+name, rename, delete, member counts). Key SHALL be immutable after creation. Instance node membership is declared by the agent (`Agent__NodeId`, value = node Key), not assigned from the console; the 实例管理 page displays the declared node with three-state badges.

#### Scenario: Connections page shows node channels
- **WHEN** a user opens the 接入通道 page
- **THEN** the page SHALL list data plane node channels (showing Key and name) alongside Cloudflare tunnel channels, with member counts and add/rename/delete actions; the default node SHALL be marked 默认 and its delete action disabled

#### Scenario: Create node form collects key and name
- **WHEN** a user creates a node from the 接入通道 page
- **THEN** the form SHALL collect both key and name, SHALL validate the key client-side (non-empty, no whitespace or `/`), and the key SHALL NOT be editable afterwards

#### Scenario: Instances page displays declared nodes
- **WHEN** a user opens the 实例管理 page
- **THEN** the page SHALL show each instance's declared node (未声明 / node name / 节点不存在 badge) and SHALL NOT offer inline binding actions

### Requirement: Route channel validation

When saving a route, the system SHALL validate its `ConnectionId`: `node:<Key>` SHALL reference an existing node by Key, tunnel IDs SHALL reference an existing tunnel. Invalid channels SHALL be rejected with `400`. The legacy `local` channel SHALL no longer exist (migrated to `node:default`).

#### Scenario: Route saved with unknown node channel
- **WHEN** a client saves a route with `ConnectionId: "node:missing"`
- **THEN** the system SHALL return `400` and SHALL NOT save the route

#### Scenario: Route saved with valid node channel
- **WHEN** a client saves a route with `ConnectionId: "node:{existing-key}"`
- **THEN** the system SHALL save the route and it SHALL be delivered only to data planes declaring that node key

### Requirement: Unified channel selection on route form

The route form SHALL offer a single 接入通道 dropdown listing data plane nodes and Cloudflare tunnels. The legacy `local` option SHALL NOT be offered anywhere.

#### Scenario: Route channel dropdown
- **WHEN** a user creates or edits a route
- **THEN** the channel dropdown SHALL list node channels (default node included) and tunnels, and SHALL NOT list `local`
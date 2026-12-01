## Why

节点绑定是控制面按实例 Id 记的状态（`InstanceNodeAssignments` 表，`PUT /api/instances/{id}/node` 为唯一写路径），gRPC 重连时按 Id 回读恢复。绑定挂在实例身份上：数据面未固定身份（未配 `Agent:Id`、未挂 agent-id 卷）时每次重启换新 Id，分配表查不到旧键 → 丢绑定、留孤儿行；即使身份稳定，绑定也是控制面侧状态，实例列表本身不落库。

改为对标 Portainer Agent 的声明模型：数据面自述所属节点，每次订阅重放，控制面收集后按声明下发节点路由。绑定不再依赖身份稳定性，也不依赖控制面侧持久化。

## What Changes

- **Agent 声明**：proto `ConfigSubscription` 追加 `node_id = 7`（追加编号，老数据面留空即「未声明」）；数据面新增 `Agent:NodeId` 配置（与 `Agent:Id/Name/Version` 同节），订阅自描述携带；compose 示例与部署文档补一行。
- **控制面收集**：连接建立时解析声明——空 → 未绑定（fail-closed，现状不变）；节点存在 → 绑定连接与内存实例并推快照（等价于今天绑定后的行为）；节点不存在 → fail-closed + 告警（不推配置，实例显示「声明的节点不存在」）。
- **移除手动绑定链路**：删除 `PUT /api/instances/{id}/node`、前端 NodeSelectModal、`InstanceNodeAssignments` 表（EF 迁移 drop）及分配读写方法；实例页节点列改只读徽标（未声明 / 节点名 / 未知节点 三态）。
- **统计口径**：节点列表 `instanceCount/onlineCount` 改由内存注册表按声明归集（不再查分配表）。

## Capabilities

### Modified Capabilities

- `in-memory-instance-store`: 实例节点来源从分配表解析改为订阅声明（三态：未声明 / 已解析 / 未知节点）；移除 REST 绑定端点。
- `grpc-config-replication`: 订阅自描述新增 `node_id`；未知节点声明不推送配置并告警。
- `data-plane-nodes`: 实例数/在线数统计改为声明归集；删除节点后声明该节点的实例转未知态并推空快照清残留。

## Impact

- **MinGo.Core**：移除 `InstanceNodeAssignment` 模型；`GatewayInstance` 保留 `NodeId/NodeName`（未知节点 = NodeId 非空 + NodeName 空）。
- **MinGo.Infrastructure**：1 个 EF 迁移 drop `InstanceNodeAssignments`；`IApiDbService` 移除 `Get/SetInstanceNodeAsync`；`GetNodesAsync` 不再统计分配。
- **MinGo.ControlPlane.Api**：`ConfigReplicationService` 声明解析；`InstancesController` 移除 `/node` 端点与 register 分配回读；`DataPlaneNodesController` 统计归集、删除节点转未知态 + 推空快照。
- **MinGo.DataPlane**：`BuildSubscription` 携带 `Agent:NodeId`。
- **frontend**：`Instances.tsx` 只读徽标三态 + 声明提示文案；删 `NodeSelectModal`；`Routes.tsx`/`Connections.tsx` 绑定文案改声明口径。
- **兼容性**：proto 追加字段，老数据面行为不变（空 = 未声明 = 今天未绑定的行为）；分配表不迁移直接 drop（旧绑定的键是实例身份，本就不可靠，无等价值可迁移）。
- **行为变化（有意为之）**：改节点归属需改 Agent 配置并重启；控制台不再提供绑定操作。

## 关键决策

- **D1 声明是唯一绑定源**：连接建立时收集一次，连接生命周期内不重解析（与「心跳不做重解析」同理）。节点归属变更 = 改 Agent 配置重启，重连即生效。
- **D2 未知节点 fail-closed**：声明了不存在的节点时不自动创建节点行（防拼写错误产生僵尸节点；实例持续声明会让已删节点复活），只告警 + 不推配置。
- **D3 实例三态**：未声明（NodeId 空）→ 不推配置；已声明已解析（NodeId + NodeName）→ 正常下发；已声明未解析（NodeId 非空、NodeName 空）→ 前端 danger 徽标「声明的节点不存在」+ 不推配置。三态由现有 `NodeId/NodeName` 字段派生，不加新字段。
- **D4 分配表直接 drop，不做数据迁移**：旧绑定的键是实例身份（不稳定），语义切换为声明后没有等价值可迁移；drop 后所有实例回到「未声明」，由运维在 Agent 侧补 `Agent:NodeId`。
- **D5 升级无惊扰**：不填 `Agent:NodeId` 的存量部署 = 未声明 = 今天未绑定的行为（不接收配置），与现网一致；声明后行为等价于今天绑定后。
- **D6 删除/重命名节点**：重命名按 NodeId 同步内存展示名（保留现有逻辑）；删除时对声明该节点的在线连接推空快照清残留（声明仍在，重连依旧 fail-closed），内存态转未知（NodeName 置空）。
- **D7 统计归集**：`DataPlaneNodesController` 已从内存注册表归集 `OnlineCount`，`InstanceCount` 同样移到这里（`ApiDbService.GetNodesAsync` 只出节点本体 + 路由引用数），两条统计同源，避免分配表口径残留。

## 收集时序（连接建立）

```
DP 订阅（携带 node_id）
  → RegisterInstanceAsync（内存实例）
  → 解析声明：
      空            → 未绑定（log，不推快照）
      节点存在       → SetNode + 实例 NodeId/NodeName + BuildConfigSnapshotAsync(nodeId) 推全量
      节点不存在     → 连接 NodeId 保持空串 + 实例 NodeId=声明值/NodeName=空 + 告警 log（不推快照）
```

未知节点时连接 NodeId 必须保持空串（而非声明值）：`DataPlaneRuleCompiler.BelongsToTargetNode` 对非节点通道（隧道）在 targetNodeId 非空时恒真，若把声明值写进连接态，隧道路由会泄漏给 fail-closed 的实例。实例记录上的 NodeId=声明值仅供 UI 展示「节点不存在」徽标。

未知节点状态在节点被创建/重命名后如何恢复：节点创建不触发重推（实例仍按声明对不上）——运维在 Agent 侧修正声明或创建同名节点后，实例下次重连（或手动「重载」命令触发全量重推）即恢复。控制面不主动轮询对账（最小方案，实例量大时可加）。

## 移除清单

- `InstancesController.PUT /api/instances/{id}/node` + `SetInstanceNodeRequest`；register 端点的分配回读块；控制器不再注入 `IApiDbService`/`ConfigReplicationService`（仅 `/node` 用）。
- `ApiDbService.GetInstanceNodeAsync/SetInstanceNodeAsync`、`AppDbContext.InstanceNodeAssignments`、实体与配置、`IApiDbService` 接口成员。
- EF 迁移 drop 表。
- 前端 `NodeSelectModal.tsx`、`Instances.tsx` 行内下拉与 `nodePicker`、`api/client.ts` 的 `setInstanceNode`。

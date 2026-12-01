## 1. proto 与数据面声明

- [x] 1.1 `dataplane.proto`：`ConfigSubscription` 追加 `string node_id = 7;`（注释沿用「追加编号」约定），重新生成 gRPC 代码。
- [x] 1.2 `ConfigSyncService.BuildSubscription`：读取 `Agent:NodeId`（trim，空 = 未声明）写入 `node_id`。
- [x] 1.3 `docker-compose.agent.yml`、`docker-compose.yml`（数据面服务）与 `docs/Server-Agent架构与部署.md`：补 `Agent__NodeId` 示例与说明（不填 = 未声明，不接收配置）。

## 2. 控制面收集与三态

- [x] 2.1 `ConfigReplicationService.ReplicateConfig`：声明解析替代分配表回读——空 → 未绑定（现行为）；节点存在 → `SetNode` + `UpdateInstanceNodeAsync` + 推全量快照；不存在 → 连接 NodeId 保持空串（防隧道路由泄漏）+ `UpdateInstanceNodeAsync(声明值, null)` + 告警 log「declared node X not found, no config pushed」。
- [x] 2.2 节点解析复用 `IApiDbService.GetNodeAsync`；解析用 `CreateScope`（与现有回读一致）。

## 3. 移除分配表与手动绑定（后端）

- [x] 3.1 EF 迁移：drop `InstanceNodeAssignments`；`AppDbContext`/`ProxyEntityConfigurations` 移除实体与 DbSet。
- [x] 3.2 `IApiDbService`/`ApiDbService`：移除 `GetInstanceNodeAsync`/`SetInstanceNodeAsync`；`GetNodesAsync` 不再统计分配（`InstanceCount` 置 0 或移出返回模型）。
- [x] 3.3 `InstancesController`：移除 `PUT /{id}/node`、`SetInstanceNodeRequest`、register 分配回读；清理不再使用的注入（`IApiDbService`、`ConfigReplicationService`）。
- [x] 3.4 `DataPlaneNodesController`：`GetNodes` 归集 `InstanceCount`（内存注册表按 `NodeId` 计数）与 `OnlineCount`；`DeleteNode` 把声明该节点的实例转未知态（NodeName 置空）+ 推空快照；`RenameNode` 保留 NodeName 同步。
- [x] 3.5 `MinGo.Core.Models`：移除 `InstanceNodeAssignment` 记录类型。

## 4. 前端

- [x] 4.1 `Instances.tsx`：节点列改只读徽标三态——未声明（secondary badge，title 提示「在数据面配置 Agent__NodeId」）/ 节点名（success badge）/ 未知节点（danger badge，title 显示「声明的节点 {id} 不存在」）；移除行内下拉、`NodeSelectModal` 引用；筛选文案「未绑定」→「未声明」。
- [x] 4.2 删除 `NodeSelectModal.tsx`；`api/client.ts` 移除 `setInstanceNode`；`Routes.tsx` 节点通道提示文案改声明口径；`Connections.tsx` 节点区文案检查。
- [x] 4.3 `types`：`GatewayInstance` 保持 `nodeId/nodeName`（无字段变化）。

## 5. 测试与验证

- [x] 5.1 单测：声明解析三态（未声明/已解析/未知节点 fail-closed）、节点删除转未知态与空快照、`GetNodes` 统计归集；移除/改写引用分配表的既有用例。`dotnet test MinGo.ReverseProxy.slnx` 全绿。
- [x] 5.2 `pnpm build` 通过；`dotnet build` 0 错误。
- [x] 5.3 浏览器验证（Development 或 Production + 真实库）：实例页三态徽标；老数据面（不升级）连接后仍显示未声明且不接收配置；节点重命名后实例徽标随动；删除节点 → 实例转未知态。
- [x] 5.4 部署环境验证（需真实 DP）：DP 配 `Agent__NodeId` → 实例页徽标 + 该节点路由下发（CP 日志 FullSync）；DP 声明不存在节点 → 不推配置 + 告警日志 + 实例页 danger 徽标；重启 CP/DP → 声明自愈（无丢失）。

## 6. 规格与文档

- [x] 6.1 openspec spec delta：`in-memory-instance-store`（绑定 Requirement 改声明语义、移除 REST 绑定 Scenario）、`grpc-config-replication`（node_id 自描述）、`data-plane-nodes`（统计口径）。
- [x] 6.2 `docs/Server-Agent架构与部署.md` 第 7 节更新；AGENTS.md 记录决策与验证结果。

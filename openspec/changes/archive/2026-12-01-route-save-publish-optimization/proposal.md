## Why

隧道通道路由保存时，发布对账串行等待多个 Cloudflare API 往返（`ReconcileTunnelAsync`：GetConfiguration → GetTunnel → ListZones → 逐域名 ListDnsRecords，必要时 PutConfiguration / 建删 DNS），多域名时保存 1-3 秒+；期间路由弹窗无任何保存中反馈（按钮不 loading，可重复提交）；发布冲突只拼成一条长 toast，可读性差。

节点通道路由不受影响（保存本来就快，gRPC 广播在后台事件队列）。

## What Changes

- **对账并行化**：`ReconcileTunnelAsync` 内读操作并发——`GetConfiguration/GetTunnel/ListZones` 一次 `Task.WhenAll`；托管/下架域名的 DNS 查询按域名并发；写操作（PutConfiguration、Create/DeleteDnsRecord）保持串行（Cloudflare 写顺序与速率限制）。对外语义与 `ReconcileReport` 形状不变。
- **保存中反馈**：路由弹窗保存按钮 loading + 禁用，防重复提交。
- **发布结果结构化**：完全成功 → 自动关闭弹窗 + 摘要 toast；存在冲突或失败 → 弹窗保持打开，面板逐条展示冲突/错误（含「可在接入通道页手动同步」提示），toast 只做摘要。

## Capabilities

### Modified Capabilities

- `cloudflare-tunnel-connections`: 隧道对账读操作并发执行，对外行为与返回形状不变。

## Impact

- **MinGo.ControlPlane.Api**：`CloudflareSyncService.ReconcileTunnelAsync` 并行化；`ApiManagementController.PublishAsync` 不变（仍同步返回结构化 `RoutePublishInfo`）。
- **frontend**：`Routes.tsx` 弹窗新增 saving 状态与发布结果面板，成功/冲突/失败三条展示路径。
- **测试**：无 `ReconcileTunnelAsync` 直测（已确认），以既有单测回归 + 浏览器验证为主。
- **非目标**：不做后台续跑/超时上限（发布结果即时可见，冲突不丢失）；不做校验阶段 ListTunnels 缓存。

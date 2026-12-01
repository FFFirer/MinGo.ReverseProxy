## 1. 对账并行化

- [x] 1.1 `CloudflareSyncService.ReconcileTunnelAsync` 两阶段改造：`GetConfiguration/GetTunnel/ListZones` 并发取；托管/下架域名 DNS 查询按域名并发（结果按域名归位、返回前排序）；写操作保持原顺序。
- [x] 1.2 `ApiManagementController.PublishAsync`：通道切换的双隧道对账保持旧→新串行（同域名换隧道时 DNS 删除必须先于创建，见 D3）。

## 2. 前端保存状态与结果面板

- [x] 2.1 `RouteFormModal`：saving 状态（保存按钮 loading/禁用、防重复提交、保存期间禁止关闭弹窗）；`onSave` 改为返回 `Promise<RouteSaveResponse>`。
- [x] 2.2 发布结果面板：冲突逐条列出（域名 + 原因）+ 失败原因展示 +「可在接入通道页手动同步」提示；成功摘要（新建/删除 CNAME 清单）。
- [x] 2.3 `Routes.tsx` 父组件：完全成功 → 自动关闭 + 摘要 toast；有冲突/失败 → 保持弹窗打开渲染面板，toast 一行摘要。

## 3. 测试与验证

- [x] 3.1 `dotnet test MinGo.ReverseProxy.slnx` 全绿（既有用例回归；对账无直测，重点跑 CloudflareSyncService/Controller 相关用例）。
- [x] 3.2 `pnpm build` 通过；`dotnet build` 0 错误。
- [x] 3.3 浏览器验证：Production + 已配置 Cloudflare 环境保存隧道路由，观察等待缩短与保存中反馈；构造冲突场景（域名已有指向他处的 CNAME）确认面板逐条展示、弹窗不关闭；未配置 CF 时保存 400 提示路径正常。

## 4. 规格与文档

- [x] 4.1 openspec spec delta：`cloudflare-tunnel-connections`（对账读并发）。
- [x] 4.2 AGENTS.md 记录决策与验证结果（合并进本次会话的 AGENTS.md 更新）。

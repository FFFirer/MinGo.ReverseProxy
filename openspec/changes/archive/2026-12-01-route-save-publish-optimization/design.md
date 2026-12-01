## 关键决策

- **D1 读并发、写串行**：读操作（GetConfiguration/GetTunnel/ListZones、逐域名 ListDnsRecords）之间无依赖，`Task.WhenAll` 并发后整体等待 ≈ 2 个 CF 往返（原为 N+3 个串行）；写操作（PutConfiguration、Create/DeleteDnsRecord）保持原有串行顺序——Create 依赖 PutConfiguration 之后的稳定状态，且 CF API 写请求有速率限制。
- **D2 冲突结果保序**：`ReconcileReport` 的 `created/deleted/kept/conflicts` 按域名收集（`ConcurrentBag` 或索引槽），返回前按域名排序，保证多次保存的展示稳定，不因并发乱序。
- **D3 通道切换双隧道保持串行**：`PublishAsync` 对 previous + 当前两个隧道保持旧→新串行对账。并非互不依赖：同一域名从隧道 A 换到 B 时，DNS 必须先由 A 对账删除旧 CNAME、再由 B 对账创建新 CNAME——并发会有一半概率 B 先读到旧 CNAME 报冲突、随后 A 删除，最终域名无记录。通道切换是低频操作，主要延迟来自单隧道对账，收益由 D1 覆盖。
- **D4 成功自动关闭、失败保持打开**：无冲突且 `publish.ok` → 关闭弹窗 + success toast；有冲突或失败 → 弹窗保持打开并渲染结果面板（逐条冲突 + 失败原因），用户确认后手动关闭——报错可见性优先于流程速度。
- **D5 面板与 toast 分工**：面板承载结构化明细（新建/删除的 CNAME 清单、逐条冲突），toast 只做一行摘要；不再拼接长字符串进 toast。
- **D6 不做后台续跑**：对账仍同步完成并即时返回结果（用户已确认方案）；并行化后的等待由按钮 loading 态承接，剩余等待可感知、可预期。

## 实现要点

- `ReconcileTunnelAsync` 改造为「并发读 → 顺序写」两阶段；`ct` 贯通所有 CF 调用。
- 前端 `RouteFormModal` 增加 `saving` signal 与 `publishResult` signal：`handleSubmit` 置 saving → `onSave` 返回结果后按 D4 分支——成功路径关闭弹窗（结果经父组件 toast 摘要）；冲突/失败路径把结构化结果写回弹窗渲染面板。`onSave` 由 `() => void` 改为返回 `Promise<RouteSaveResponse>`。
- `Routes.tsx` 父组件 `handleSave` 拆分「列表刷新 + 关闭/保持打开」两个职责，返回发布结果给弹窗。

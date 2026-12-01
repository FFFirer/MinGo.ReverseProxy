## ADDED Requirements

### Requirement: 单隧道对账 SHALL 读并行、写串行

单次隧道对账的读取（隧道详情、配置、zone 列表、各域名 DNS 记录）SHALL 并行发起以减少往返；写入（ingress PUT、CNAME 创建/删除）SHALL 串行执行并保证报告顺序确定。多个隧道的对账之间 SHALL 保持串行（按调用顺序），以保证同一主机名在隧道间移交时先删除旧隧道规则、再创建新隧道规则。

#### Scenario: 单隧道对账读取并行

- **WHEN** 对账隧道 T，T 的配置、详情、zone 列表与若干域名 DNS 记录需要读取
- **THEN** 这些读取 SHALL 并发发起，而不是逐个等待

#### Scenario: 多隧道对账保持串行

- **WHEN** 一次发布涉及隧道 T1 → T2 的主机名移交
- **THEN** T1 的对账（含 DNS 删除）SHALL 在 T2 的对账（含 DNS 创建）之前完成，移交过程不产生域名无记录窗口

## MODIFIED Requirements

### Requirement: 路由保存 SHALL 与发布解耦并尽力而为

路由保存到本地数据库 SHALL 始终成功（校验通过时）；对 Cloudflare 的发布 SHALL 为同步尽力而为：成功后返回 `RouteSaveResponse.Publish` 包含结果，失败时把错误/冲突收集进 `Publish` 而非使路由保存失败。隧道详情页 SHALL 提供「重对账」以重试。前端表单 SHALL 在保存期间禁用提交按钮并显示保存中状态；保存失败时 SHALL 在表单内显示错误（表单保持打开、已填内容不丢失）；发布存在冲突或失败时 SHALL 在表单内显示结果面板（路由已保存），用户修正后可重新保存或前往「接入通道」页手动对账。

#### Scenario: Cloudflare 发布失败不阻断路由保存

- **WHEN** 用户保存绑定隧道的路由，但 Cloudflare API 暂不可用
- **THEN** 路由 SHALL 保存成功，响应 `Publish.Published = false` 并携带错误说明
- **AND** 前端 SHALL 以警告提示用户可稍后重对账

#### Scenario: 发布成功后提示新增记录

- **WHEN** 保存隧道路由且对账创建了新 CNAME
- **THEN** 响应 SHALL 列出 `DnsCreated`，前端 SHALL 成功提示包含新增域名

#### Scenario: 发布冲突显示结果面板且不关闭表单

- **WHEN** 保存隧道路由且对账报告 CNAME 冲突（`Conflicts` 非空）或发布失败
- **THEN** 前端 SHALL 保持表单打开，显示结果面板（冲突域名列表 / 失败说明与 dnsCreated/dnsDeleted 汇总），并给出「修正后重新保存，或在接入通道页手动对账」提示
- **AND** 路由本身已保存，列表 SHALL 已刷新

#### Scenario: 保存失败显示错误且保留输入

- **WHEN** 保存请求失败（校验 400 或网络/服务错误）
- **THEN** 前端 SHALL 在表单内显示「保存失败」与错误消息，表单保持打开且用户输入不丢失

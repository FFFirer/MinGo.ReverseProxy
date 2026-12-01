# Cloudflare Tunnel Connections

## Purpose

网关支持把 Cloudflare Tunnel 作为与本地数据面并列的「接入通道」：隧道经 Cloudflare API 在控制面内完成增删改查，路由通过 `ConnectionId` 选择发布到本地数据面或某个隧道；发布到隧道的路由由控制面对账到该隧道的 ingress 规则与 DNS 记录（网关回源模式，流量经隧道 → 本地数据面）。Cloudflare 接入配置在「设置」页管理并落库（仿 Portainer 模式），配置节仅作默认值兜底；Token 读取一律脱敏，不回显明文。
## Requirements
### Requirement: 路由 SHALL 通过 ConnectionId 选择接入通道

`RouteConfig.ConnectionId` SHALL 取值为 `node:<NodeId>`（数据面节点通道，见 `data-plane-nodes`）或某个 Cloudflare 隧道 ID。空值或空白 SHALL 视为 `node:default`。新增路由默认 SHALL 为 `node:default`，存量 `local` 路由在升级迁移后 SHALL 改写为 `node:default`（`local` 通道不再存在）。数据面（YARP）SHALL 忽略该字段、继续处理本地流量。

**ADDED**: `ConnectionId` SHALL 只决定流量从哪里进入，不决定转发规则装在哪个进程。绑定隧道的启用路由 SHALL 同时在隧道 ingress（hostname → 本地数据面回源地址）与数据面转发规则（同一匹配条件 → 后端集群）两处生效；数据面生成规则时 SHALL NOT 按隧道 `ConnectionId` 过滤路由（节点通道按 `node:` 过滤，见 `grpc-config-replication`）。

#### Scenario: 新建路由默认走默认节点

- **WHEN** 用户在路由表单中不修改接入通道
- **THEN** 保存的 `ConnectionId` 为 `node:default`，路由照常发布到声明默认节点的数据面

#### Scenario: 历史路由升级后仍走本地数据面

- **WHEN** 数据库升级应用接入通道改写迁移
- **THEN** 已有 `local` 路由的 `ConnectionId` SHALL 为 `node:default`，行为与升级前一致

#### Scenario: 绑定隧道的启用路由同时产出数据面规则

- **WHEN** 一条启用路由的 `ConnectionId` 为某个隧道 ID
- **THEN** 该隧道 ingress 里存在指向本地数据面回源地址的 hostname 规则
- **AND** 下发给数据面的配置里存在同匹配条件、指向该路由集群的转发规则

#### Scenario: 隧道流量经数据面而非直连后端

- **WHEN** 请求经隧道 ingress 回源到本地数据面
- **THEN** 数据面按自身的同条件规则转发到后端集群，SHALL NOT 出现「隧道直连后端」的配置形态（回源地址始终指向数据面）

### Requirement: 接入配置 SHALL 在设置页管理且不回显

Cloudflare 接入配置（API Token、AccountId、请求超时）SHALL 在「设置」页编辑并持久化到数据库（单行配置，仿 Portainer 实例管理模式）；`Cloudflare` 配置节（appsettings / 环境变量）SHALL 仅作为未保存时的默认值兜底。DataPlaneOrigin、TunnelOrigins 与 DefaultCatchAll 为部署拓扑参数，SHALL 始终来自配置节。任何 API 响应与页面 SHALL NOT 回显 Token 明文（读取返回脱敏值，保存时空值或含 `***` 视为不修改）。未配置 Token 时，接入通道页面 SHALL 指引用户前往设置页，隧道接口 SHALL 返回 503 而不是报错泄漏内部细节。

#### Scenario: 未配置凭据

- **WHEN** 设置页与配置节均未提供 API Token，且前端调用隧道相关接口
- **THEN** 接口 SHALL 返回 `503` 与「Cloudflare 不可用/未配置」说明
- **AND** 接入通道页面 SHALL 指引前往设置页配置，而非展示报错堆栈

#### Scenario: 设置页保存后立即生效

- **WHEN** 用户在设置页填写 API Token 并保存
- **THEN** 后续请求 SHALL 使用该 Token，无需重启控制面

#### Scenario: 凭据不出现在任何输出中

- **WHEN** 用户打开设置页或调用设置/状态接口
- **THEN** 响应 SHALL 只包含脱敏 Token（前 4 字符 + `***`）、AccountId、超时与状态，不含 Token 原文

### Requirement: 隧道资源 SHALL 经 Cloudflare API 实时管理

隧道 SHALL 不建本地表。控制面 SHALL 通过 Cloudflare API 提供隧道的查询、创建、重命名、删除；创建时 SHALL 使用 `config_src: cloudflare`（远程管理）。删除隧道时若存在绑定该隧道的路由，SHALL 返回 `409` 并列出冲突路由。

#### Scenario: 删除仍被路由引用的隧道

- **WHEN** 某路由的 `ConnectionId` 指向隧道 T 且用户请求删除 T
- **THEN** 接口 SHALL 返回 `409`，T SHALL 保持存在

#### Scenario: 删除未被引用的隧道

- **WHEN** 无任何路由绑定隧道 T 且用户请求删除 T
- **THEN** T SHALL 经 Cloudflare API 删除并从接入通道列表消失

### Requirement: 发布到隧道的路由 SHALL 强制配置匹配域名

`ConnectionId` 为隧道 ID 的路由 SHALL 必须配置 `match.host`，且该 host SHALL 通过域名语法校验（支持 `*.` 通配符，拒绝 scheme、路径、端口）。保存时后端 SHALL 校验隧道在 Cloudflare 上存在，且同一 host 不得绑定到不同隧道。

#### Scenario: 隧道路由缺少匹配域名

- **WHEN** 用户为路由选择隧道但未填写匹配域名
- **THEN** 前端表单 SHALL 提示「发布到隧道的路由必须配置匹配域名」且不提交

#### Scenario: 同一域名绑定到不同隧道

- **WHEN** 路由 A（绑定隧道 T1）已占用 `api.example.com`，用户把路由 B 的 host 也设为 `api.example.com` 并绑定 T2
- **THEN** 保存 SHALL 返回 `400`，说明域名已被 T1 占用

### Requirement: 隧道 ingress SHALL 按隧道生效回源地址对账

回源地址由 cloudflared 在**连接器自身网络命名空间**解析，因此 SHALL 是连接器可达的地址：compose 服务名形态（默认 `http://data-plane:8080`）只在连接器加入同一 user-defined bridge/overlay 网络时成立，否则 SHALL 使用宿主地址 + 发布端口。

控制面 SHALL 以「绑定该隧道的本地路由」为**所有权清单**（含停用路由），其中启用路由的 hostname 为**生效清单**，并按以下规则合并到隧道 ingress：生效清单内 hostname 的规则 SHALL 覆盖为该隧道的生效回源地址且不带路径，同 hostname 的重复条目 SHALL 合并为一条；生效清单中缺失的 hostname SHALL 插入兜底规则之前；属于所有权清单但已不生效的 hostname SHALL 移除；其余 hostname 中 service 恰等于生效回源地址的历史痕迹规则 SHALL 移除，其它用户规则（含用户手写的兜底规则内容）SHALL 原样保留；末尾无 hostname 的兜底规则缺失时 SHALL 追加 `Cloudflare:DefaultCatchAll`（默认 `http_status:404`）。合并无变化时 SHALL 不发起 PUT。

生效回源地址 SHALL 取 `Cloudflare:TunnelOrigins` 中按隧道名（忽略大小写与首尾空白）命中且 Origin 非空的首个条目，未命中时 SHALL 回退 `Cloudflare:DataPlaneOrigin`；隧道名为空或覆盖列表缺失 SHALL 视为未命中而不是错误。

#### Scenario: 绑定路由后对账新增 ingress 规则

- **WHEN** 路由「api」以 `api.example.com` 绑定隧道 T 并启用，执行对账
- **THEN** T 的 ingress SHALL 新增 `api.example.com → <T 的生效回源地址>`
- **AND** 若原 ingress 无兜底规则，末尾 SHALL 追加 `http_status:404` 兜底

#### Scenario: 用户手写的非托管规则不受影响

- **WHEN** 用户已在 Cloudflare 侧为 `blog.example.com` 配置直连 origin 的规则，且该域名不属于所有权清单
- **THEN** 对账 SHALL 原样保留该规则

#### Scenario: 解除绑定后移除陈旧托管规则

- **WHEN** 路由「api」改回节点通道（`node:*`）或删除，重新对账 T
- **THEN** T 的 ingress 中指向网关 origin 且 host 为 `api.example.com` 的规则 SHALL 被移除

#### Scenario: 路由停用后摘除指向外部地址的规则

- **WHEN** `old.example.com` 的路由由启用改为停用，其在 ingress 中的规则 service 是连接器专用的宿主地址（与生效回源地址不同）
- **THEN** 对账 SHALL 依据所有权清单移除该规则，而不是把它误判为用户手写规则永久保留

#### Scenario: 更换回源地址不产生重复规则

- **WHEN** 隧道 T 的生效回源地址由 `http://data-plane:8080` 改为 `http://192.168.88.134:8080`，`api.example.com` 仍在生效清单内
- **THEN** 对账 SHALL 把该 hostname 的原位规则改写为新地址，且 ingress 中该 hostname SHALL 只有一条规则

#### Scenario: 按隧道名覆盖回源地址

- **WHEN** 配置节提供 `Cloudflare:TunnelOrigins = [{ TunnelName: "home", Origin: "http://192.168.88.134:8080" }]`，隧道名为 `Home`
- **THEN** 该隧道的对账 SHALL 使用覆盖地址并在 ingress 视图中标记来源为隧道级覆盖
- **AND** 其他未命中的隧道 SHALL 继续使用 `Cloudflare:DataPlaneOrigin`

#### Scenario: 兜底规则已有用户内容

- **WHEN** 隧道 ingress 末尾已存在 `http://fallback.example` 兜底规则
- **THEN** 对账 SHALL 保留该兜底内容，不覆盖为 `http_status:404`

### Requirement: 单隧道对账 SHALL 读并行、写串行

单次隧道对账的读取（隧道详情、配置、zone 列表、各域名 DNS 记录）SHALL 并行发起以减少往返；写入（ingress PUT、CNAME 创建/删除）SHALL 串行执行并保证报告顺序确定。多个隧道的对账之间 SHALL 保持串行（按调用顺序），以保证同一主机名在隧道间移交时先删除旧隧道规则、再创建新隧道规则。

#### Scenario: 单隧道对账读取并行

- **WHEN** 对账隧道 T，T 的配置、详情、zone 列表与若干域名 DNS 记录需要读取
- **THEN** 这些读取 SHALL 并发发起，而不是逐个等待

#### Scenario: 多隧道对账保持串行

- **WHEN** 一次发布涉及隧道 T1 → T2 的主机名移交
- **THEN** T1 的对账（含 DNS 删除）SHALL 在 T2 的对账（含 DNS 创建）之前完成，移交过程不产生域名无记录窗口

### Requirement: 隧道详情 SHALL 说明生效回源地址及其来源

隧道详情展开区 SHALL 展示该隧道的生效回源地址、来源（全局默认 / 隧道级覆盖）与归属分级的 ingress 表格，并分别列出「托管但缺失」「所有权内但已停用」「回源地址与生效地址不一致（漂移）」三类域名，使用户能判断地址是否可能为连接器不可达。归属为「CF 面板手工」的规则 SHALL 与 MinGo 托管规则视觉区分。

#### Scenario: 展示隧道级覆盖

- **WHEN** 隧道命中 `TunnelOrigins` 覆盖项
- **THEN** 展开区 SHALL 显示该覆盖地址并标注「隧道级覆盖」

#### Scenario: 漂移域名可见

- **WHEN** 托管 hostname 在 ingress 中的 service 与生效回源地址不同
- **THEN** 展开区 SHALL 列出该域名并提示可通过重对账统一

### Requirement: 隧道域名 SHALL 自动创建与清理 CNAME 记录

对账 SHALL 为托管 hostname 在最长后缀匹配的 zone 中创建 CNAME 记录，指向 `<tunnel-id>.cfargotunnel.com` 且 `proxied: true`；记录已存在但内容不是隧道目标时 SHALL 报告冲突而不是覆盖。移除托管规则时 SHALL 仅当 CNAME 内容仍等于隧道目标才删除，否则 SHALL 保留并报告。

#### Scenario: 首次绑定创建 CNAME

- **WHEN** 托管 hostname `api.example.com` 在 `example.com` zone 中尚无 CNAME 记录
- **THEN** 对账 SHALL 创建 `api.example.com → <tunnel-id>.cfargotunnel.com`（proxied）

#### Scenario: CNAME 指向其他目标

- **WHEN** `api.example.com` 已有 CNAME 指向别的地址
- **THEN** 对账 SHALL 不覆盖该记录，并在报告中列出冲突

#### Scenario: 解除绑定后删除 CNAME

- **WHEN** `api.example.com` 的 CNAME 内容等于隧道目标，且该 host 退出托管清单
- **THEN** 对账 SHALL 删除该 CNAME 记录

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

### Requirement: 隧道流量 SHALL 不会被数据面重定向成 HTTPS 循环

数据面 SHALL 继续通过 X-Forwarded-Proto 识别隧道回源的 HTTPS 请求：cloudflared 回源携带 `X-Forwarded-Proto: https`，HttpsRedirect 策略据此 SHALL 不触发 308 重定向，从而避免隧道流量重定向循环。此行为依赖既有 ForwardedHeaders 顺序，本需求不新增数据面代码。

#### Scenario: 隧道回源请求不重定向

- **WHEN** cloudflared 以 `X-Forwarded-Proto: https` 向数据面回源
- **THEN** 请求 SHALL 被正常代理，不返回 `308`

### Requirement: 接入通道列表 SHALL 汇总节点与隧道

`GET /api/connections` SHALL 返回数据面节点通道与全部 Cloudflare 隧道（含状态），供路由表单选择通道与接入通道页面展示。Cloudflare 不可用时该接口 SHALL 仍返回节点通道而不是整体失败。

#### Scenario: Cloudflare 不可用时仍可选节点通道

- **WHEN** Cloudflare 凭据缺失或 API 故障
- **THEN** `GET /api/connections` SHALL 返回节点通道（隧道列表为空或忽略），路由表单 SHALL 仍可保存节点通道路由

### Requirement: 隧道接入模式 SHALL 在控制台说明其转发链路

选择外部隧道作为接入通道时，路由表单 SHALL 说明该路由将生成的两条底层规则（隧道 ingress 回源到数据面、数据面转发到目标集群），并在路由列表中标注这类路由「经数据面转发」。说明文案 SHALL 与实际编译行为一致，避免运维误以为隧道自己完成了后端寻址。

#### Scenario: 表单展示隧道链路说明

- **WHEN** 用户在路由表单把接入通道切到某个隧道
- **THEN** 表单显示该路由会同时生成隧道 ingress 回源规则与数据面转发规则，并点明下一跳是本地数据面

#### Scenario: 列表标注中转语义

- **WHEN** 路由列表渲染一条绑定隧道的路由
- **THEN** 接入通道列在该路由上标注「经数据面转发」


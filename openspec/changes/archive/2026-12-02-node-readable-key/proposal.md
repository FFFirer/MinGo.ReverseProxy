# Proposal: 数据面节点改用人类可读 Key 作为主键

## 问题

部署实测暴露：`Agent__NodeId` 声明提示「节点不存在」。根因是节点创建时 `Id` 为随机 GUID，而接入通道页只展示名称——运维无法得知要填的引用值；即便复制到 GUID，实例列表与节点列表之间也没有任何可读的对应关系。

## 方案

按用户决策：「agent_nodeid 改成人类可读的 id 而不是 guid，接入通道中的数据面节点同理。节点的名称 id 分开，guid 仍保留作为唯一标识，但不是主键」。

- `DataPlaneNodes` 增加 `Key`（人类可读业务标识，**主键**）：路由通道 `node:<Key>` 与 Agent 声明 `Agent__NodeId` 的引用值，创建后不可改。
- 原 `Id` 降为内部 GUID 唯一标识（唯一索引，非主键），重命名不影响它。
- `Name` 保持展示名，可重命名。
- 迁移回填存量数据：非默认行 Key 取 Name（重名加 `-1`/`-2` 后缀），默认行 Key=`default`、Id 归一为固定 GUID；路由引用 `node:<旧Id>` 改写为 `node:<Key>`，孤儿引用保持原样。

## 影响

- 后端：实体/配置/模型/`IApiDbService`/节点控制器（创建请求改为 key+name，路由参数 `{key}`）/`NodeDeclarationResolver`（连接态用 Key）。
- 前端：节点页新增「标识」列与 key+name 创建表单（key 创建后不可改）；实例页筛选与名称解析按 key；路由表单通道值不变（后端返回即 `node:<key>`）。
- 存量路由的 `node:<GUID>` 引用由迁移一次性改写，部署后无需手工调整。

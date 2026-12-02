# Design: 数据面节点 Key 语义

## 实体模型（DataPlaneNodeEntity）

| 字段 | 约束 | 语义 |
| --- | --- | --- |
| `Key` | 主键，max 64 | 人类可读业务标识：路由 `node:<Key>` 与 `Agent__NodeId` 的引用值；创建后不可改 |
| `Id` | 非空，唯一索引，max 64 | 内部 GUID 标识，创建时生成，恒定；不参与任何引用 |
| `Name` | 非空，max 128 | 展示名，可重命名 |

`NodeDeclarationResolver.Resolve` 契约不变的三态，但已解析分支返回 `(node.Key, node.Key, node.Name)`——连接态 NodeId 写入 Key，路由编译器按 Key 匹配。

## API 变更（/api/data-plane-nodes）

- `POST` 请求体改为 `{ key, name }`：key 必填、禁止空白与 `/`（400），重复返回 409；服务端生成 GUID `Id`。
- `PUT /{key}`（重命名，只改 Name）、`DELETE /{key}` 路径参数改为 Key。
- 列表返回 `Key`/`Id`/`Name` + 计数；实例计数按实例内存态声明的 Key 归集。

## 迁移（20261202015730_NodeReadableKey）

SQLite 主键切换经 EF 表重建实现；回填 SQL 插在 `AddColumn(Key)` 与 `AddPrimaryKey(Key)` 之间（重建会原样携带已回填值）：

1. 非默认行：`Key = Name`，重名按 rowid 顺序加 `-1`/`-2` 后缀；
2. 默认行（旧 Id=`default`）：`Key = 'default'`；
3. 兜底去重：与 default 撞 Key 或残余重复 Key 的行追加 `-rowid`；
4. 路由改写：`node:<旧Id>` → `node:<Key>`（`node:default` 与孤儿引用不动，孤儿用 `EXISTS` 守卫避免子查询 NULL 违反非空约束）；
5. 默认行 `Id` 归一为固定 GUID `00000000-0000-0000-0000-000000000001`。

`Down()` 先按 Key 反查 Id 把路由引用改回 `node:<Id>`，再删 Key 列。

已用临时 SQLite 库实测：默认行、GUID 节点、重名去重（sh/sh-1）、路由改写、孤儿保留、隧道引用不动，全部符合预期；唯一索引 `IX_DataPlaneNodes_Id` 生效。

## 前端

- 节点页：新增「标识」列（mono 字体）；新建弹窗收集 key+name（key 前端预检非空/无空白无 `/`，创建后不可改）；重命名仅 Name；删除/默认判定按 key。
- 实例页：节点筛选下拉 `value={n.key}`；`nodeName` 按 key 匹配。
- 路由表单：通道选项值来自后端 `ConnectionSummary.Id`（即 `node:<key>`），无改动。

## 非目标

- 不提供 Key 修改能力（重建节点 + 迁移路由引用可达到同样效果，人工操作）。
- 不做节点级联删除（沿用 409 fail-closed）。

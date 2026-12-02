# Tasks: 节点 Key 语义改造

## 1. EF 迁移

- [x] 1.1 `DataPlaneNodeEntity` 增加 `Key`，`Id` 保留为内部 GUID 唯一标识（配置 `HasKey(Key)` + `Id` 唯一索引 + `IsRequired`）
- [x] 1.2 生成 `NodeReadableKey` 迁移并插入回填 SQL（Key 回填/去重、路由引用改写、默认行 Id 归一）
- [x] 1.3 临时库实测迁移：默认行、GUID 节点、重名、孤儿路由、隧道路由

## 2. 后端 Key 语义

- [x] 2.1 `DataPlaneNode` 模型、`NodeDeclarationResolver` 返回 Key
- [x] 2.2 `IApiDbService`/`ApiDbService` 节点方法改按 Key（创建带 key、重名查重、删除校验）
- [x] 2.3 `DataPlaneNodesController`：POST 收 key+name、路径参数 `{key}`、key 格式校验与 409
- [x] 2.4 `CloudflareSyncService` 通道列表输出 `node:<Key>`

## 3. 前端

- [x] 3.1 类型增加 `key`；client 创建/重命名/删除按 key
- [x] 3.2 接入通道页：「标识」列、key+name 创建表单（key 不可改）、默认判定按 key
- [x] 3.3 实例页：筛选与名称解析按 key

## 4. 测试

- [x] 4.1 `NodeDeclarationResolverTests` 用 Key/Id 分离的节点构造
- [x] 4.2 `DataPlaneNodesControllerTests`：创建成功/409/400（缺 key、非法 key、缺名称）、重命名 200/404
- [x] 4.3 全量 `dotnet test` + `pnpm build` 通过

## 5. 文档与验收

- [x] 5.1 openspec 变更（本目录）与主规格更新
- [x] 5.2 文档 `docs/Server-Agent架构与部署.md` 第 7 节与 AGENTS.md
- [x] 5.3 compose 示例注释：`Agent__NodeId` 填节点标识
- [x] 5.4 浏览器验收（Production + gateway.db + 真实 DP）

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MinGo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class NodeReadableKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_DataPlaneNodes",
                table: "DataPlaneNodes");

            migrationBuilder.AddColumn<string>(
                name: "Key",
                table: "DataPlaneNodes",
                type: "TEXT",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            // 数据回填（新列先落库再回填，随后 AddPrimaryKey 触发的 SQLite 表重建会原样携带这些值）：
            // 1) 非默认行：Key 取 Name，重名按插入顺序追加 -1/-2 后缀（PK 唯一性）
            migrationBuilder.Sql(
                """
                UPDATE "DataPlaneNodes" SET "Key" = "Name" || CASE WHEN (SELECT COUNT(*) FROM "DataPlaneNodes" AS d2 WHERE d2."Id" <> 'default' AND d2."Name" = "DataPlaneNodes"."Name" AND d2.rowid < "DataPlaneNodes".rowid) > 0 THEN '-' || (SELECT COUNT(*) FROM "DataPlaneNodes" AS d2 WHERE d2."Id" <> 'default' AND d2."Name" = "DataPlaneNodes"."Name" AND d2.rowid < "DataPlaneNodes".rowid) ELSE '' END WHERE "Id" <> 'default';
                """);
            // 2) 默认行 Key 固定为 default（延续 node:default 引用）
            migrationBuilder.Sql(
                """
                UPDATE "DataPlaneNodes" SET "Key" = 'default' WHERE "Id" = 'default';
                """);
            // 3) 兜底去重：与 default 撞 Key 或仍有重复 Key 的行追加 rowid 后缀（仅节点名为 default/极端重名时触发）
            migrationBuilder.Sql(
                """
                UPDATE "DataPlaneNodes" SET "Key" = "Key" || '-' || rowid WHERE "Id" <> 'default' AND ("Key" = 'default' OR "Key" IN (SELECT "Key" FROM "DataPlaneNodes" GROUP BY "Key" HAVING COUNT(*) > 1));
                """);
            // 4) 路由引用改写 node:<旧Id> → node:<Key>（node:default 已是目标形式不动；无匹配节点的孤儿引用保持原样）
            migrationBuilder.Sql(
                """
                UPDATE "ApiRoutes" SET "ConnectionId" = 'node:' || (SELECT "Key" FROM "DataPlaneNodes" WHERE "Id" = substr("ApiRoutes"."ConnectionId", 6)) WHERE "ConnectionId" LIKE 'node:%' AND "ConnectionId" <> 'node:default' AND EXISTS (SELECT 1 FROM "DataPlaneNodes" WHERE "Id" = substr("ApiRoutes"."ConnectionId", 6));
                """);
            // 5) 默认行 Id 归一为固定 GUID：Key 接管主键后 Id 退居内部唯一标识
            migrationBuilder.Sql(
                """
                UPDATE "DataPlaneNodes" SET "Id" = '00000000-0000-0000-0000-000000000001' WHERE "Id" = 'default';
                """);

            migrationBuilder.AddPrimaryKey(
                name: "PK_DataPlaneNodes",
                table: "DataPlaneNodes",
                column: "Key");

            migrationBuilder.CreateIndex(
                name: "IX_DataPlaneNodes_Id",
                table: "DataPlaneNodes",
                column: "Id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // 先按 Key 反查 Id，把路由引用改回 node:<Id>，再丢 Key 列
            migrationBuilder.Sql(
                """
                UPDATE "ApiRoutes" SET "ConnectionId" = 'node:' || (SELECT "Id" FROM "DataPlaneNodes" WHERE "Key" = substr("ApiRoutes"."ConnectionId", 6)) WHERE "ConnectionId" LIKE 'node:%' AND "ConnectionId" <> 'node:default';
                UPDATE "ApiRoutes" SET "ConnectionId" = 'node:' || (SELECT "Id" FROM "DataPlaneNodes" WHERE "Key" = 'default') WHERE "ConnectionId" = 'node:default';
                """);

            migrationBuilder.DropPrimaryKey(
                name: "PK_DataPlaneNodes",
                table: "DataPlaneNodes");

            migrationBuilder.DropIndex(
                name: "IX_DataPlaneNodes_Id",
                table: "DataPlaneNodes");

            migrationBuilder.DropColumn(
                name: "Key",
                table: "DataPlaneNodes");

            migrationBuilder.AddPrimaryKey(
                name: "PK_DataPlaneNodes",
                table: "DataPlaneNodes",
                column: "Id");
        }
    }
}

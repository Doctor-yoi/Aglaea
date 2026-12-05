using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aglaea.Plugins.ClassIsland.ClientPlugins.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "plugin_aglaea_classisland_clientplugins");

            migrationBuilder.CreateTable(
                name: "Assignments",
                schema: "plugin_aglaea_classisland_clientplugins",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PluginId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    TargetType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Assignments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Installations",
                schema: "plugin_aglaea_classisland_clientplugins",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    PluginId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Message = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Installations", x => new { x.ClientId, x.PluginId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_PluginId_TargetType_TargetId",
                schema: "plugin_aglaea_classisland_clientplugins",
                table: "Assignments",
                columns: new[] { "PluginId", "TargetType", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Assignments_TargetId",
                schema: "plugin_aglaea_classisland_clientplugins",
                table: "Assignments",
                column: "TargetId");

            migrationBuilder.CreateIndex(
                name: "IX_Installations_PluginId",
                schema: "plugin_aglaea_classisland_clientplugins",
                table: "Installations",
                column: "PluginId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Assignments",
                schema: "plugin_aglaea_classisland_clientplugins");

            migrationBuilder.DropTable(
                name: "Installations",
                schema: "plugin_aglaea_classisland_clientplugins");
        }
    }
}

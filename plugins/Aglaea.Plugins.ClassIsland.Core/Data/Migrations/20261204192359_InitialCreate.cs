using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aglaea.Plugins.ClassIsland.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "plugin_aglaea_classisland_core");

            migrationBuilder.CreateTable(
                name: "ConfigObjects",
                schema: "plugin_aglaea_classisland_core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Key = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Content = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfigObjects", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ManifestStates",
                schema: "plugin_aglaea_classisland_core",
                columns: table => new
                {
                    ClientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManifestStates", x => new { x.ClientId, x.Source });
                });

            migrationBuilder.CreateTable(
                name: "ConfigAssignments",
                schema: "plugin_aglaea_classisland_core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ObjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfigAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConfigAssignments_ConfigObjects_ObjectId",
                        column: x => x.ObjectId,
                        principalSchema: "plugin_aglaea_classisland_core",
                        principalTable: "ConfigObjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConfigAssignments_ObjectId_TargetType_TargetId",
                schema: "plugin_aglaea_classisland_core",
                table: "ConfigAssignments",
                columns: new[] { "ObjectId", "TargetType", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConfigAssignments_TargetType_TargetId",
                schema: "plugin_aglaea_classisland_core",
                table: "ConfigAssignments",
                columns: new[] { "TargetType", "TargetId" });

            migrationBuilder.CreateIndex(
                name: "IX_ConfigObjects_Kind_Key",
                schema: "plugin_aglaea_classisland_core",
                table: "ConfigObjects",
                columns: new[] { "Kind", "Key" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfigAssignments",
                schema: "plugin_aglaea_classisland_core");

            migrationBuilder.DropTable(
                name: "ManifestStates",
                schema: "plugin_aglaea_classisland_core");

            migrationBuilder.DropTable(
                name: "ConfigObjects",
                schema: "plugin_aglaea_classisland_core");
        }
    }
}

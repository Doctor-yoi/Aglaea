using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aglaea.Plugins.ClassIsland.Notifications.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "plugin_aglaea_classisland_notifications");

            migrationBuilder.CreateTable(
                name: "Records",
                schema: "plugin_aglaea_classisland_notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduleId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScheduleName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    SentBy = table.Column<Guid>(type: "uuid", nullable: true),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    OrgNodeIds = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    ClientIds = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    Content = table.Column<string>(type: "jsonb", nullable: false),
                    Deliveries = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Records", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Schedules",
                schema: "plugin_aglaea_classisland_notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    OrgNodeIds = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    ClientIds = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    Recurrence = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TimeOfDay = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    DaysOfWeek = table.Column<int[]>(type: "integer[]", nullable: false),
                    TimeZone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    NextRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Content = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Schedules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Records_ScheduleId",
                schema: "plugin_aglaea_classisland_notifications",
                table: "Records",
                column: "ScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_Records_SentAt",
                schema: "plugin_aglaea_classisland_notifications",
                table: "Records",
                column: "SentAt");

            migrationBuilder.CreateIndex(
                name: "IX_Schedules_NextRunAt",
                schema: "plugin_aglaea_classisland_notifications",
                table: "Schedules",
                column: "NextRunAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Records",
                schema: "plugin_aglaea_classisland_notifications");

            migrationBuilder.DropTable(
                name: "Schedules",
                schema: "plugin_aglaea_classisland_notifications");
        }
    }
}

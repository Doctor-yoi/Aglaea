using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aglaea.Kernel.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddClients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clients",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Cuid = table.Column<Guid>(type: "uuid", nullable: false),
                    BindingId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OrgNodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovalState = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EnrollmentCodeId = table.Column<Guid>(type: "uuid", nullable: true),
                    RegisteredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastIp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ClientVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ComputerName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    HardwareFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Info = table.Column<string>(type: "jsonb", nullable: true),
                    Capabilities = table.Column<List<string>>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Clients_EnrollmentCodes_EnrollmentCodeId",
                        column: x => x.EnrollmentCodeId,
                        principalTable: "EnrollmentCodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Clients_OrgNodes_OrgNodeId",
                        column: x => x.OrgNodeId,
                        principalTable: "OrgNodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clients_ComputerName",
                table: "Clients",
                column: "ComputerName");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_Cuid",
                table: "Clients",
                column: "Cuid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Clients_EnrollmentCodeId",
                table: "Clients",
                column: "EnrollmentCodeId");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_HardwareFingerprint",
                table: "Clients",
                column: "HardwareFingerprint");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_OrgNodeId",
                table: "Clients",
                column: "OrgNodeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Clients");
        }
    }
}

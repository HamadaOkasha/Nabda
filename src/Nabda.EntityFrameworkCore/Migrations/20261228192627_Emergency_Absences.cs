using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Emergency_Absences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmergencyClosureEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    StartUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OriginalEndUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ChangedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsCancelled = table.Column<bool>(type: "bit", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmergencyClosureEvents", x => x.Id);
                    table.UniqueConstraint("AK_EmergencyClosureEvents_Id_TenantId", x => new { x.Id, x.TenantId });
                    table.CheckConstraint("CK_EmergencyClosureEvents_Times", "[EndUtc] > [StartUtc]");
                    table.ForeignKey(
                        name: "FK_EmergencyClosureEvents_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmergencyClosureAppointments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    EventId = table.Column<int>(type: "int", nullable: false),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    ResumeStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    OldBranchId = table.Column<int>(type: "int", nullable: false),
                    OldDate = table.Column<DateOnly>(type: "date", nullable: false),
                    OldStartTime = table.Column<TimeOnly>(type: "time", nullable: true),
                    NotifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ContactedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ContactedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    Outcome = table.Column<byte>(type: "tinyint", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecidedBy = table.Column<byte>(type: "tinyint", nullable: true),
                    DecidedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    NewBranchId = table.Column<int>(type: "int", nullable: true),
                    NewDate = table.Column<DateOnly>(type: "date", nullable: true),
                    NewStartTime = table.Column<TimeOnly>(type: "time", nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmergencyClosureAppointments", x => x.Id);
                    table.UniqueConstraint("AK_EmergencyClosureAppointments_Id_TenantId", x => new { x.Id, x.TenantId });
                    table.ForeignKey(
                        name: "FK_EmergencyClosureAppointments_Appointments_AppointmentId_TenantId",
                        columns: x => new { x.AppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmergencyClosureAppointments_EmergencyClosureEvents_EventId_TenantId",
                        columns: x => new { x.EventId, x.TenantId },
                        principalTable: "EmergencyClosureEvents",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmergencyClosureTargets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    EventId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: true),
                    ScheduleSessionId = table.Column<int>(type: "int", nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmergencyClosureTargets", x => x.Id);
                    table.CheckConstraint("CK_EmergencyClosureTargets_One", "([BranchId] IS NULL AND [ScheduleSessionId] IS NOT NULL) OR ([BranchId] IS NOT NULL AND [ScheduleSessionId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_EmergencyClosureTargets_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmergencyClosureTargets_EmergencyClosureEvents_EventId_TenantId",
                        columns: x => new { x.EventId, x.TenantId },
                        principalTable: "EmergencyClosureEvents",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmergencyClosureTargets_ScheduleSessions_ScheduleSessionId",
                        column: x => x.ScheduleSessionId,
                        principalTable: "ScheduleSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmergencyRescheduleOffers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ClosureAppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ScheduleSessionId = table.Column<int>(type: "int", nullable: false),
                    SessionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time", nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmergencyRescheduleOffers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmergencyRescheduleOffers_EmergencyClosureAppointments_ClosureAppointmentId_TenantId",
                        columns: x => new { x.ClosureAppointmentId, x.TenantId },
                        principalTable: "EmergencyClosureAppointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyClosureAppointments_AppointmentId_TenantId",
                table: "EmergencyClosureAppointments",
                columns: new[] { "AppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyClosureAppointments_EventId_TenantId",
                table: "EmergencyClosureAppointments",
                columns: new[] { "EventId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyClosureAppointments_Open",
                table: "EmergencyClosureAppointments",
                column: "AppointmentId",
                unique: true,
                filter: "[Outcome] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyClosureAppointments_TenantId_EventId_Outcome",
                table: "EmergencyClosureAppointments",
                columns: new[] { "TenantId", "EventId", "Outcome" });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyClosureEvents_TenantId_EndUtc",
                table: "EmergencyClosureEvents",
                columns: new[] { "TenantId", "EndUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyClosureTargets_BranchId",
                table: "EmergencyClosureTargets",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyClosureTargets_EventId_TenantId",
                table: "EmergencyClosureTargets",
                columns: new[] { "EventId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyClosureTargets_ScheduleSessionId",
                table: "EmergencyClosureTargets",
                column: "ScheduleSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyRescheduleOffers_ClosureAppointmentId_TenantId",
                table: "EmergencyRescheduleOffers",
                columns: new[] { "ClosureAppointmentId", "TenantId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmergencyClosureTargets");

            migrationBuilder.DropTable(
                name: "EmergencyRescheduleOffers");

            migrationBuilder.DropTable(
                name: "EmergencyClosureAppointments");

            migrationBuilder.DropTable(
                name: "EmergencyClosureEvents");
        }
    }
}

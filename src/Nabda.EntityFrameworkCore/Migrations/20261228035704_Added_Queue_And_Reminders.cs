using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Added_Queue_And_Reminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FullName",
                table: "TenantPatients",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "NormalizedName",
                table: "TenantPatients",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(
                "UPDATE t SET FullName = p.FullName, NormalizedName = p.NormalizedName " +
                "FROM TenantPatients t JOIN Patients p ON p.Id = t.PatientId");

            migrationBuilder.AddColumn<DateTime>(
                name: "RemindedAt",
                table: "Appointments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "QueueEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ScheduleSessionId = table.Column<int>(type: "int", nullable: false),
                    QueueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    QueueNumber = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    CheckInTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CalledTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SkippedTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StartTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsUrgent = table.Column<bool>(type: "bit", nullable: false),
                    UrgentReason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SkipCount = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QueueEntries", x => x.Id);
                    table.UniqueConstraint("AK_QueueEntries_Id_TenantId", x => new { x.Id, x.TenantId });
                    table.CheckConstraint("CK_QueueEntries_Urgent", "[IsUrgent] = 0 OR [UrgentReason] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_QueueEntries_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QueueEntries_Appointments_AppointmentId_TenantId",
                        columns: x => new { x.AppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "QueueStatusHistories",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    QueueEntryId = table.Column<long>(type: "bigint", nullable: false),
                    FromStatus = table.Column<byte>(type: "tinyint", nullable: true),
                    ToStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QueueStatusHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_QueueStatusHistories_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QueueStatusHistories_QueueEntries_QueueEntryId_TenantId",
                        columns: x => new { x.QueueEntryId, x.TenantId },
                        principalTable: "QueueEntries",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_TenantId_CreationTime",
                table: "NotificationLogs",
                columns: new[] { "TenantId", "CreationTime" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_LocalDate",
                table: "Appointments",
                column: "LocalDate",
                filter: "[Status] = 1 AND [RemindedAt] IS NULL AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_AppointmentId",
                table: "QueueEntries",
                column: "AppointmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_AppointmentId_TenantId",
                table: "QueueEntries",
                columns: new[] { "AppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_InConsultation",
                table: "QueueEntries",
                column: "TenantId",
                unique: true,
                filter: "[Status] = 2");

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_TenantId_QueueDate_ScheduleSessionId_QueueNumber",
                table: "QueueEntries",
                columns: new[] { "TenantId", "QueueDate", "ScheduleSessionId", "QueueNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_QueueStatusHistories_QueueEntryId_TenantId",
                table: "QueueStatusHistories",
                columns: new[] { "QueueEntryId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_QueueStatusHistories_TenantId",
                table: "QueueStatusHistories",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "QueueStatusHistories");

            migrationBuilder.DropTable(
                name: "QueueEntries");

            migrationBuilder.DropIndex(
                name: "IX_NotificationLogs_TenantId_CreationTime",
                table: "NotificationLogs");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_LocalDate",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "FullName",
                table: "TenantPatients");

            migrationBuilder.DropColumn(
                name: "NormalizedName",
                table: "TenantPatients");

            migrationBuilder.DropColumn(
                name: "RemindedAt",
                table: "Appointments");
        }
    }
}

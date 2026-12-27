using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Added_Booking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Appointments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<string>(type: "varchar(8)", unicode: false, maxLength: 8, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    PaymentStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    Source = table.Column<byte>(type: "tinyint", nullable: false),
                    Type = table.Column<byte>(type: "tinyint", nullable: false),
                    ServiceName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    BufferMinutes = table.Column<int>(type: "int", nullable: false),
                    CancellationDeadlineHours = table.Column<int>(type: "int", nullable: false),
                    KeepDeposit = table.Column<bool>(type: "bit", nullable: false),
                    Requirements = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    RescheduleCount = table.Column<int>(type: "int", nullable: false),
                    OriginalAppointmentId = table.Column<long>(type: "bigint", nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    DoctorId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    ScheduleSessionId = table.Column<int>(type: "int", nullable: false),
                    SessionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LocalDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time(0)", nullable: true),
                    EndTime = table.Column<TimeOnly>(type: "time(0)", nullable: true),
                    StartUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BlockedUntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UsesReservedSlot = table.Column<bool>(type: "bit", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Appointments", x => x.Id);
                    table.UniqueConstraint("AK_Appointments_Id_TenantId", x => new { x.Id, x.TenantId });
                    table.CheckConstraint("CK_Appointments_Price", "[Price] >= 0");
                    table.CheckConstraint("CK_Appointments_Times", "([StartTime] IS NULL AND [EndTime] IS NULL AND [StartUtc] IS NULL AND [EndUtc] IS NULL AND [BlockedUntilUtc] IS NULL) OR ([StartTime] IS NOT NULL AND [EndTime] IS NOT NULL AND [StartUtc] IS NOT NULL AND [EndUtc] IS NOT NULL AND [BlockedUntilUtc] IS NOT NULL AND [EndUtc] > [StartUtc] AND [BlockedUntilUtc] >= [EndUtc])");
                    table.ForeignKey(
                        name: "FK_Appointments_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointments_Appointments_OriginalAppointmentId_TenantId",
                        columns: x => new { x.OriginalAppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointments_Branches_BranchId_DoctorId",
                        columns: x => new { x.BranchId, x.DoctorId },
                        principalTable: "Branches",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointments_Doctors_DoctorId",
                        column: x => x.DoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointments_ScheduleSessions_ScheduleSessionId_DoctorId",
                        columns: x => new { x.ScheduleSessionId, x.DoctorId },
                        principalTable: "ScheduleSessions",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointments_Services_ServiceId_DoctorId",
                        columns: x => new { x.ServiceId, x.DoctorId },
                        principalTable: "Services",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IdempotencyRecords",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Scope = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Key = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestHash = table.Column<byte[]>(type: "varbinary(32)", maxLength: 32, nullable: false),
                    ResultReference = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdempotencyRecords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AppointmentHolds",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Phone = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReleasedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExtendedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    DoctorId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    ScheduleSessionId = table.Column<int>(type: "int", nullable: false),
                    SessionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LocalDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time(0)", nullable: true),
                    EndTime = table.Column<TimeOnly>(type: "time(0)", nullable: true),
                    StartUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EndUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    BlockedUntilUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UsesReservedSlot = table.Column<bool>(type: "bit", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentHolds", x => x.Id);
                    table.CheckConstraint("CK_AppointmentHolds_Price", "[Price] >= 0");
                    table.CheckConstraint("CK_AppointmentHolds_Times", "([StartTime] IS NULL AND [EndTime] IS NULL AND [StartUtc] IS NULL AND [EndUtc] IS NULL AND [BlockedUntilUtc] IS NULL) OR ([StartTime] IS NOT NULL AND [EndTime] IS NOT NULL AND [StartUtc] IS NOT NULL AND [EndUtc] IS NOT NULL AND [BlockedUntilUtc] IS NOT NULL AND [EndUtc] > [StartUtc] AND [BlockedUntilUtc] >= [EndUtc])");
                    table.ForeignKey(
                        name: "FK_AppointmentHolds_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentHolds_Appointments_AppointmentId_TenantId",
                        columns: x => new { x.AppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentHolds_Branches_BranchId_DoctorId",
                        columns: x => new { x.BranchId, x.DoctorId },
                        principalTable: "Branches",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentHolds_Doctors_DoctorId",
                        column: x => x.DoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentHolds_ScheduleSessions_ScheduleSessionId_DoctorId",
                        columns: x => new { x.ScheduleSessionId, x.DoctorId },
                        principalTable: "ScheduleSessions",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentHolds_Services_ServiceId_DoctorId",
                        columns: x => new { x.ServiceId, x.DoctorId },
                        principalTable: "Services",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AppointmentStatusHistory",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<byte>(type: "tinyint", nullable: false),
                    FromStatus = table.Column<byte>(type: "tinyint", nullable: true),
                    ToStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    OldStart = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NewStart = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ActorType = table.Column<byte>(type: "tinyint", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentStatusHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppointmentStatusHistory_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentStatusHistory_Appointments_AppointmentId_TenantId",
                        columns: x => new { x.AppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentHolds_AppointmentId_TenantId",
                table: "AppointmentHolds",
                columns: new[] { "AppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentHolds_BranchId_DoctorId",
                table: "AppointmentHolds",
                columns: new[] { "BranchId", "DoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentHolds_DoctorId",
                table: "AppointmentHolds",
                column: "DoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentHolds_PublicId",
                table: "AppointmentHolds",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentHolds_ScheduleSessionId_DoctorId",
                table: "AppointmentHolds",
                columns: new[] { "ScheduleSessionId", "DoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentHolds_ServiceId_DoctorId",
                table: "AppointmentHolds",
                columns: new[] { "ServiceId", "DoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentHolds_TenantId_LocalDate_ExpiresAt",
                table: "AppointmentHolds",
                columns: new[] { "TenantId", "LocalDate", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentHolds_TenantId_SessionDate_ScheduleSessionId",
                table: "AppointmentHolds",
                columns: new[] { "TenantId", "SessionDate", "ScheduleSessionId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentHolds_TenantId_StartUtc",
                table: "AppointmentHolds",
                columns: new[] { "TenantId", "StartUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_BranchId_DoctorId",
                table: "Appointments",
                columns: new[] { "BranchId", "DoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_DoctorId",
                table: "Appointments",
                column: "DoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_Number",
                table: "Appointments",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_OriginalAppointmentId_TenantId",
                table: "Appointments",
                columns: new[] { "OriginalAppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_ScheduleSessionId_DoctorId",
                table: "Appointments",
                columns: new[] { "ScheduleSessionId", "DoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_ServiceId_DoctorId",
                table: "Appointments",
                columns: new[] { "ServiceId", "DoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_LocalDate_Status",
                table: "Appointments",
                columns: new[] { "TenantId", "LocalDate", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_TenantId_SessionDate_ScheduleSessionId",
                table: "Appointments",
                columns: new[] { "TenantId", "SessionDate", "ScheduleSessionId" });

            migrationBuilder.CreateIndex(
                name: "UX_Appointments_Slot",
                table: "Appointments",
                columns: new[] { "TenantId", "StartUtc" },
                unique: true,
                filter: "[StartUtc] IS NOT NULL AND [IsDeleted] = 0 AND [Status] IN (0, 1, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentStatusHistory_AppointmentId_TenantId",
                table: "AppointmentStatusHistory",
                columns: new[] { "AppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentStatusHistory_TenantId",
                table: "AppointmentStatusHistory",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_IdempotencyRecords_Key",
                table: "IdempotencyRecords",
                columns: new[] { "Scope", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppointmentHolds");

            migrationBuilder.DropTable(
                name: "AppointmentStatusHistory");

            migrationBuilder.DropTable(
                name: "IdempotencyRecords");

            migrationBuilder.DropTable(
                name: "Appointments");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Added_Clinic_Setup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Branches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    OwnerDoctorId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    GeoUnitId = table.Column<int>(type: "int", nullable: false),
                    Latitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true),
                    Longitude = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: true),
                    Phone = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    InactiveReason = table.Column<byte>(type: "tinyint", nullable: true),
                    IsPublished = table.Column<bool>(type: "bit", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Branches", x => x.Id);
                    table.UniqueConstraint("AK_Branches_Id_OwnerDoctorId", x => new { x.Id, x.OwnerDoctorId });
                    table.ForeignKey(
                        name: "FK_Branches_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Branches_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Branches_GeoUnits_GeoUnitId",
                        column: x => x.GeoUnitId,
                        principalTable: "GeoUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClinicPaymentAccounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Method = table.Column<byte>(type: "tinyint", nullable: false),
                    AccountNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    AccountName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClinicPaymentAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClinicPaymentAccounts_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DoctorSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    AutoConfirm = table.Column<bool>(type: "bit", nullable: false),
                    MinNoticeMinutes = table.Column<int>(type: "int", nullable: false),
                    MaxDaysAhead = table.Column<int>(type: "int", nullable: false),
                    CancellationDeadlineHours = table.Column<int>(type: "int", nullable: false),
                    KeepDepositAfterDeadline = table.Column<bool>(type: "bit", nullable: false),
                    LateAfterMinutes = table.Column<int>(type: "int", nullable: false),
                    BookingPaused = table.Column<bool>(type: "bit", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoctorSettings", x => x.Id);
                    table.CheckConstraint("CK_DoctorSettings_CancellationDeadlineHours", "[CancellationDeadlineHours] BETWEEN 0 AND 48");
                    table.CheckConstraint("CK_DoctorSettings_NotNegative", "[MinNoticeMinutes] >= 0 AND [MaxDaysAhead] >= 0 AND [LateAfterMinutes] >= 0");
                    table.ForeignKey(
                        name: "FK_DoctorSettings_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Services",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    OwnerDoctorId = table.Column<int>(type: "int", nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    NameEn = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Type = table.Column<byte>(type: "tinyint", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    BufferMinutes = table.Column<int>(type: "int", nullable: false),
                    PaymentPolicy = table.Column<byte>(type: "tinyint", nullable: false),
                    DepositAmount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: true),
                    NeedsApproval = table.Column<bool>(type: "bit", nullable: false),
                    BookingEnabled = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Services", x => x.Id);
                    table.UniqueConstraint("AK_Services_Id_OwnerDoctorId", x => new { x.Id, x.OwnerDoctorId });
                    table.CheckConstraint("CK_Services_BufferMinutes", "[BufferMinutes] BETWEEN 0 AND 120");
                    table.CheckConstraint("CK_Services_DepositAmount", "[DepositAmount] IS NULL OR ([DepositAmount] >= 0 AND [DepositAmount] <= [Price])");
                    table.CheckConstraint("CK_Services_DurationMinutes", "[DurationMinutes] BETWEEN 5 AND 480");
                    table.CheckConstraint("CK_Services_Price", "[Price] >= 0");
                    table.ForeignKey(
                        name: "FK_Services_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Services_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ScheduleSessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    OwnerDoctorId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    DayOfWeek = table.Column<int>(type: "int", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time(0)", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time(0)", nullable: false),
                    Mode = table.Column<byte>(type: "tinyint", nullable: false),
                    SlotMinutes = table.Column<int>(type: "int", nullable: false),
                    Capacity = table.Column<int>(type: "int", nullable: true),
                    ClinicReservedSlots = table.Column<int>(type: "int", nullable: false),
                    OnlineBookingEnabled = table.Column<bool>(type: "bit", nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleSessions", x => x.Id);
                    table.UniqueConstraint("AK_ScheduleSessions_Id_OwnerDoctorId", x => new { x.Id, x.OwnerDoctorId });
                    table.CheckConstraint("CK_ScheduleSessions_Capacity", "([Mode] = 0 AND [Capacity] IS NULL) OR ([Mode] <> 0 AND [Capacity] IS NOT NULL AND [Capacity] > 0)");
                    table.CheckConstraint("CK_ScheduleSessions_ClinicReservedSlots", "[ClinicReservedSlots] >= 0 AND ([Capacity] IS NULL OR [ClinicReservedSlots] <= [Capacity])");
                    table.CheckConstraint("CK_ScheduleSessions_SlotMinutes", "[Mode] = 1 OR [SlotMinutes] BETWEEN 5 AND 240");
                    table.CheckConstraint("CK_ScheduleSessions_Times", "[StartTime] <> [EndTime]");
                    table.CheckConstraint("CK_ScheduleSessions_ValidTo", "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
                    table.ForeignKey(
                        name: "FK_ScheduleSessions_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScheduleSessions_Branches_BranchId_OwnerDoctorId",
                        columns: x => new { x.BranchId, x.OwnerDoctorId },
                        principalTable: "Branches",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScheduleSessions_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProcedureRequirements",
                columns: table => new
                {
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    OwnerDoctorId = table.Column<int>(type: "int", nullable: false),
                    MinAge = table.Column<int>(type: "int", nullable: true),
                    MaxAge = table.Column<int>(type: "int", nullable: true),
                    Gender = table.Column<byte>(type: "tinyint", nullable: true),
                    ReferralRequired = table.Column<bool>(type: "bit", nullable: false),
                    Preparation = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RequiredDocuments = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RequiredTests = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcedureRequirements", x => x.ServiceId);
                    table.ForeignKey(
                        name: "FK_ProcedureRequirements_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProcedureRequirements_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProcedureRequirements_Services_ServiceId_OwnerDoctorId",
                        columns: x => new { x.ServiceId, x.OwnerDoctorId },
                        principalTable: "Services",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServiceBranches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    OwnerDoctorId = table.Column<int>(type: "int", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceBranches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServiceBranches_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceBranches_Branches_BranchId_OwnerDoctorId",
                        columns: x => new { x.BranchId, x.OwnerDoctorId },
                        principalTable: "Branches",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceBranches_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceBranches_Services_ServiceId_OwnerDoctorId",
                        columns: x => new { x.ServiceId, x.OwnerDoctorId },
                        principalTable: "Services",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ScheduleBreaks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    OwnerDoctorId = table.Column<int>(type: "int", nullable: false),
                    ScheduleSessionId = table.Column<int>(type: "int", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time(0)", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time(0)", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleBreaks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ScheduleBreaks_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScheduleBreaks_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScheduleBreaks_ScheduleSessions_ScheduleSessionId_OwnerDoctorId",
                        columns: x => new { x.ScheduleSessionId, x.OwnerDoctorId },
                        principalTable: "ScheduleSessions",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ScheduleExceptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    OwnerDoctorId = table.Column<int>(type: "int", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time(0)", nullable: true),
                    EndTime = table.Column<TimeOnly>(type: "time(0)", nullable: true),
                    BranchId = table.Column<int>(type: "int", nullable: true),
                    ScheduleSessionId = table.Column<int>(type: "int", nullable: true),
                    Type = table.Column<byte>(type: "tinyint", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduleExceptions", x => x.Id);
                    table.CheckConstraint("CK_ScheduleExceptions_Dates", "[ToDate] >= [FromDate]");
                    table.CheckConstraint("CK_ScheduleExceptions_Times", "([StartTime] IS NULL AND [EndTime] IS NULL) OR ([StartTime] IS NOT NULL AND [EndTime] IS NOT NULL AND [StartTime] <> [EndTime])");
                    table.ForeignKey(
                        name: "FK_ScheduleExceptions_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScheduleExceptions_Branches_BranchId_OwnerDoctorId",
                        columns: x => new { x.BranchId, x.OwnerDoctorId },
                        principalTable: "Branches",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScheduleExceptions_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ScheduleExceptions_ScheduleSessions_ScheduleSessionId_OwnerDoctorId",
                        columns: x => new { x.ScheduleSessionId, x.OwnerDoctorId },
                        principalTable: "ScheduleSessions",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SessionServices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    OwnerDoctorId = table.Column<int>(type: "int", nullable: false),
                    ScheduleSessionId = table.Column<int>(type: "int", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeleterUserId = table.Column<long>(type: "bigint", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionServices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SessionServices_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SessionServices_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SessionServices_ScheduleSessions_ScheduleSessionId_OwnerDoctorId",
                        columns: x => new { x.ScheduleSessionId, x.OwnerDoctorId },
                        principalTable: "ScheduleSessions",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SessionServices_Services_ServiceId_OwnerDoctorId",
                        columns: x => new { x.ServiceId, x.OwnerDoctorId },
                        principalTable: "Services",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Branches_GeoUnitId",
                table: "Branches",
                column: "GeoUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_Branches_OwnerDoctorId",
                table: "Branches",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_Branches_TenantId_OwnerDoctorId",
                table: "Branches",
                columns: new[] { "TenantId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClinicPaymentAccounts_TenantId",
                table: "ClinicPaymentAccounts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_DoctorSettings_TenantId",
                table: "DoctorSettings",
                column: "TenantId",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProcedureRequirements_OwnerDoctorId",
                table: "ProcedureRequirements",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_ProcedureRequirements_ServiceId_OwnerDoctorId",
                table: "ProcedureRequirements",
                columns: new[] { "ServiceId", "OwnerDoctorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProcedureRequirements_TenantId_OwnerDoctorId",
                table: "ProcedureRequirements",
                columns: new[] { "TenantId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleBreaks_OwnerDoctorId",
                table: "ScheduleBreaks",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleBreaks_ScheduleSessionId_OwnerDoctorId",
                table: "ScheduleBreaks",
                columns: new[] { "ScheduleSessionId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleBreaks_TenantId_OwnerDoctorId",
                table: "ScheduleBreaks",
                columns: new[] { "TenantId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleExceptions_BranchId_OwnerDoctorId",
                table: "ScheduleExceptions",
                columns: new[] { "BranchId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleExceptions_OwnerDoctorId",
                table: "ScheduleExceptions",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleExceptions_ScheduleSessionId_OwnerDoctorId",
                table: "ScheduleExceptions",
                columns: new[] { "ScheduleSessionId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleExceptions_TenantId_OwnerDoctorId",
                table: "ScheduleExceptions",
                columns: new[] { "TenantId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleSessions_BranchId_OwnerDoctorId",
                table: "ScheduleSessions",
                columns: new[] { "BranchId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleSessions_OwnerDoctorId",
                table: "ScheduleSessions",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_ScheduleSessions_TenantId_OwnerDoctorId",
                table: "ScheduleSessions",
                columns: new[] { "TenantId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceBranches_BranchId_OwnerDoctorId",
                table: "ServiceBranches",
                columns: new[] { "BranchId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceBranches_OwnerDoctorId",
                table: "ServiceBranches",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceBranches_ServiceId_BranchId",
                table: "ServiceBranches",
                columns: new[] { "ServiceId", "BranchId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceBranches_ServiceId_OwnerDoctorId",
                table: "ServiceBranches",
                columns: new[] { "ServiceId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceBranches_TenantId_OwnerDoctorId",
                table: "ServiceBranches",
                columns: new[] { "TenantId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Services_OwnerDoctorId",
                table: "Services",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_Services_TenantId_OwnerDoctorId",
                table: "Services",
                columns: new[] { "TenantId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_SessionServices_OwnerDoctorId",
                table: "SessionServices",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionServices_ScheduleSessionId_OwnerDoctorId",
                table: "SessionServices",
                columns: new[] { "ScheduleSessionId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_SessionServices_ScheduleSessionId_ServiceId",
                table: "SessionServices",
                columns: new[] { "ScheduleSessionId", "ServiceId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_SessionServices_ServiceId_OwnerDoctorId",
                table: "SessionServices",
                columns: new[] { "ServiceId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_SessionServices_TenantId_OwnerDoctorId",
                table: "SessionServices",
                columns: new[] { "TenantId", "OwnerDoctorId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClinicPaymentAccounts");

            migrationBuilder.DropTable(
                name: "DoctorSettings");

            migrationBuilder.DropTable(
                name: "ProcedureRequirements");

            migrationBuilder.DropTable(
                name: "ScheduleBreaks");

            migrationBuilder.DropTable(
                name: "ScheduleExceptions");

            migrationBuilder.DropTable(
                name: "ServiceBranches");

            migrationBuilder.DropTable(
                name: "SessionServices");

            migrationBuilder.DropTable(
                name: "ScheduleSessions");

            migrationBuilder.DropTable(
                name: "Services");

            migrationBuilder.DropTable(
                name: "Branches");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Added_Subscriptions : Migration
    {
        private static readonly string[] OwnedTables =
        {
            "Branches", "Services", "ProcedureRequirements", "ServiceBranches", "ScheduleSessions", "ScheduleBreaks",
            "SessionServices", "ScheduleExceptions"
        };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccountStatusReason",
                table: "Doctors",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DoctorApplicationId",
                table: "AbpTenants",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Discriminator",
                table: "AbpEditions",
                type: "nvarchar(21)",
                maxLength: 21,
                nullable: false,
                defaultValue: "Edition"); // The rows that exist are not plans

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "AbpEditions",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyPrice",
                table: "AbpEditions",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameAr",
                table: "AbpEditions",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                table: "AbpEditions",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlatformPayments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DoctorId = table.Column<int>(type: "int", nullable: false),
                    PlanId = table.Column<int>(type: "int", nullable: false),
                    Months = table.Column<int>(type: "int", nullable: false),
                    Method = table.Column<byte>(type: "tinyint", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ExpectedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformPayments", x => x.Id);
                    table.CheckConstraint("CK_PlatformPayments_Amount", "[Amount] >= 0 AND [Months] BETWEEN 1 AND 12");
                    table.ForeignKey(
                        name: "FK_PlatformPayments_AbpEditions_PlanId",
                        column: x => x.PlanId,
                        principalTable: "AbpEditions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformPayments_Doctors_DoctorId",
                        column: x => x.DoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Subscriptions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    PlanId = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<byte>(type: "tinyint", nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: true),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: true),
                    AnchorDay = table.Column<int>(type: "int", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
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
                    table.PrimaryKey("PK_Subscriptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Subscriptions_AbpEditions_PlanId",
                        column: x => x.PlanId,
                        principalTable: "AbpEditions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Subscriptions_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubscriptionPeriods",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SubscriptionId = table.Column<int>(type: "int", nullable: false),
                    PaymentId = table.Column<long>(type: "bigint", nullable: false),
                    PlanId = table.Column<int>(type: "int", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionPeriods", x => x.Id);
                    table.CheckConstraint("CK_SubscriptionPeriods_Dates", "[EndDate] >= [StartDate]");
                    table.ForeignKey(
                        name: "FK_SubscriptionPeriods_AbpEditions_PlanId",
                        column: x => x.PlanId,
                        principalTable: "AbpEditions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionPeriods_PlatformPayments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "PlatformPayments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionPeriods_Subscriptions_SubscriptionId",
                        column: x => x.SubscriptionId,
                        principalTable: "Subscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AbpTenants_DoctorApplicationId",
                table: "AbpTenants",
                column: "DoctorApplicationId",
                unique: true,
                filter: "[DoctorApplicationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformPayments_DoctorId",
                table: "PlatformPayments",
                column: "DoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformPayments_Method_ReferenceNumber",
                table: "PlatformPayments",
                columns: new[] { "Method", "ReferenceNumber" },
                unique: true,
                filter: "[ReferenceNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformPayments_PlanId",
                table: "PlatformPayments",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriods_PaymentId",
                table: "SubscriptionPeriods",
                column: "PaymentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriods_PlanId",
                table: "SubscriptionPeriods",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionPeriods_SubscriptionId",
                table: "SubscriptionPeriods",
                column: "SubscriptionId");

            migrationBuilder.CreateIndex(
                name: "IX_Subscriptions_PlanId",
                table: "Subscriptions",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_Subscriptions_State_PeriodEnd",
                table: "Subscriptions",
                columns: new[] { "State", "PeriodEnd" });

            migrationBuilder.CreateIndex(
                name: "IX_Subscriptions_TenantId",
                table: "Subscriptions",
                column: "TenantId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AbpTenants_DoctorApplications_DoctorApplicationId",
                table: "AbpTenants",
                column: "DoctorApplicationId",
                principalTable: "DoctorApplications",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // A row of a clinic belongs to the doctor of that clinic. EF cannot describe a key with a nullable column.
            migrationBuilder.Sql("CREATE UNIQUE INDEX IX_Doctors_Id_TenantId ON Doctors (Id, TenantId)");
            foreach (var table in OwnedTables)
            {
                migrationBuilder.Sql(
                    $"ALTER TABLE {table} ADD CONSTRAINT FK_{table}_Doctors_OwnerDoctorId_TenantId " +
                    "FOREIGN KEY (OwnerDoctorId, TenantId) REFERENCES Doctors (Id, TenantId)");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in OwnedTables)
            {
                migrationBuilder.Sql($"ALTER TABLE {table} DROP CONSTRAINT FK_{table}_Doctors_OwnerDoctorId_TenantId");
            }

            migrationBuilder.Sql("DROP INDEX IX_Doctors_Id_TenantId ON Doctors");

            migrationBuilder.DropForeignKey(
                name: "FK_AbpTenants_DoctorApplications_DoctorApplicationId",
                table: "AbpTenants");

            migrationBuilder.DropTable(
                name: "SubscriptionPeriods");

            migrationBuilder.DropTable(
                name: "PlatformPayments");

            migrationBuilder.DropTable(
                name: "Subscriptions");

            migrationBuilder.DropIndex(
                name: "IX_AbpTenants_DoctorApplicationId",
                table: "AbpTenants");

            migrationBuilder.DropColumn(
                name: "AccountStatusReason",
                table: "Doctors");

            migrationBuilder.DropColumn(
                name: "DoctorApplicationId",
                table: "AbpTenants");

            migrationBuilder.DropColumn(
                name: "Discriminator",
                table: "AbpEditions");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "AbpEditions");

            migrationBuilder.DropColumn(
                name: "MonthlyPrice",
                table: "AbpEditions");

            migrationBuilder.DropColumn(
                name: "NameAr",
                table: "AbpEditions");

            migrationBuilder.DropColumn(
                name: "SortOrder",
                table: "AbpEditions");
        }
    }
}

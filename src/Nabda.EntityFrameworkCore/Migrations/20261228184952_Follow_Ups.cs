using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Follow_Ups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FollowUpEntitlements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    OriginalAppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    CompletedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    MaxCount = table.Column<int>(type: "int", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    BufferMinutes = table.Column<int>(type: "int", nullable: false),
                    PaymentPolicy = table.Column<byte>(type: "tinyint", nullable: false),
                    DepositAmount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FollowUpEntitlements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FollowUpEntitlements_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FollowUpEntitlements_Appointments_OriginalAppointmentId_TenantId",
                        columns: x => new { x.OriginalAppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FollowUpPolicies",
                columns: table => new
                {
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: true),
                    OwnerDoctorId = table.Column<int>(type: "int", nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    MaxCount = table.Column<int>(type: "int", nullable: false),
                    ValidityDays = table.Column<int>(type: "int", nullable: false),
                    Price = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    DurationMinutes = table.Column<int>(type: "int", nullable: false),
                    PaymentPolicy = table.Column<byte>(type: "tinyint", nullable: false),
                    DepositAmount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: true),
                    NeedsApproval = table.Column<bool>(type: "bit", nullable: false),
                    OnlineBookingEnabled = table.Column<bool>(type: "bit", nullable: false),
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
                    table.PrimaryKey("PK_FollowUpPolicies", x => x.ServiceId);
                    table.ForeignKey(
                        name: "FK_FollowUpPolicies_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FollowUpPolicies_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FollowUpPolicies_Services_ServiceId_OwnerDoctorId",
                        columns: x => new { x.ServiceId, x.OwnerDoctorId },
                        principalTable: "Services",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FollowUpPolicyBranches",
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
                    table.PrimaryKey("PK_FollowUpPolicyBranches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FollowUpPolicyBranches_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FollowUpPolicyBranches_Branches_BranchId_OwnerDoctorId",
                        columns: x => new { x.BranchId, x.OwnerDoctorId },
                        principalTable: "Branches",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FollowUpPolicyBranches_Doctors_OwnerDoctorId",
                        column: x => x.OwnerDoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FollowUpPolicyBranches_Services_ServiceId_OwnerDoctorId",
                        columns: x => new { x.ServiceId, x.OwnerDoctorId },
                        principalTable: "Services",
                        principalColumns: new[] { "Id", "OwnerDoctorId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_Original",
                table: "Appointments",
                sql: "[Type] = 1 AND [OriginalAppointmentId] IS NULL OR [Type] = 2 AND [OriginalAppointmentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpEntitlements_OriginalAppointmentId",
                table: "FollowUpEntitlements",
                column: "OriginalAppointmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpEntitlements_OriginalAppointmentId_TenantId",
                table: "FollowUpEntitlements",
                columns: new[] { "OriginalAppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpEntitlements_TenantId",
                table: "FollowUpEntitlements",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpPolicies_OwnerDoctorId",
                table: "FollowUpPolicies",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpPolicies_ServiceId_OwnerDoctorId",
                table: "FollowUpPolicies",
                columns: new[] { "ServiceId", "OwnerDoctorId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpPolicies_TenantId_OwnerDoctorId",
                table: "FollowUpPolicies",
                columns: new[] { "TenantId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpPolicyBranches_BranchId_OwnerDoctorId",
                table: "FollowUpPolicyBranches",
                columns: new[] { "BranchId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpPolicyBranches_OwnerDoctorId",
                table: "FollowUpPolicyBranches",
                column: "OwnerDoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpPolicyBranches_ServiceId_BranchId",
                table: "FollowUpPolicyBranches",
                columns: new[] { "ServiceId", "BranchId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpPolicyBranches_ServiceId_OwnerDoctorId",
                table: "FollowUpPolicyBranches",
                columns: new[] { "ServiceId", "OwnerDoctorId" });

            migrationBuilder.CreateIndex(
                name: "IX_FollowUpPolicyBranches_TenantId_OwnerDoctorId",
                table: "FollowUpPolicyBranches",
                columns: new[] { "TenantId", "OwnerDoctorId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FollowUpEntitlements");

            migrationBuilder.DropTable(
                name: "FollowUpPolicies");

            migrationBuilder.DropTable(
                name: "FollowUpPolicyBranches");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_Original",
                table: "Appointments");
        }
    }
}

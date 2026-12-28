using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Appointment_Payments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ConfirmWhenPaid",
                table: "Appointments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "DepositDue",
                table: "Appointments",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "KeepsPayment",
                table: "Appointments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "CancellationDeadlineHours",
                table: "AppointmentHolds",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "DepositDue",
                table: "AppointmentHolds",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "KeepDeposit",
                table: "AppointmentHolds",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AppointmentPayments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    Method = table.Column<byte>(type: "tinyint", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ReceiptFileId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SentBy = table.Column<byte>(type: "tinyint", nullable: false),
                    RejectReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentPayments", x => x.Id);
                    table.UniqueConstraint("AK_AppointmentPayments_Id_TenantId", x => new { x.Id, x.TenantId });
                    table.CheckConstraint("CK_AppointmentPayments_Amount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_AppointmentPayments_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentPayments_Appointments_AppointmentId_TenantId",
                        columns: x => new { x.AppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AppointmentPayments_StoredFiles_ReceiptFileId",
                        column: x => x.ReceiptFileId,
                        principalTable: "StoredFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentRefunds",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    AppointmentPaymentId = table.Column<long>(type: "bigint", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Method = table.Column<byte>(type: "tinyint", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentRefunds", x => x.Id);
                    table.CheckConstraint("CK_PaymentRefunds_Amount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_PaymentRefunds_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentRefunds_AppointmentPayments_AppointmentPaymentId_TenantId",
                        columns: x => new { x.AppointmentPaymentId, x.TenantId },
                        principalTable: "AppointmentPayments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentVerificationLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    AppointmentPaymentId = table.Column<long>(type: "bigint", nullable: false),
                    FromStatus = table.Column<byte>(type: "tinyint", nullable: true),
                    ToStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentVerificationLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentVerificationLogs_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentVerificationLogs_AppointmentPayments_AppointmentPaymentId_TenantId",
                        columns: x => new { x.AppointmentPaymentId, x.TenantId },
                        principalTable: "AppointmentPayments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentPayments_AppointmentId_TenantId",
                table: "AppointmentPayments",
                columns: new[] { "AppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentPayments_ReceiptFileId",
                table: "AppointmentPayments",
                column: "ReceiptFileId");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentPayments_TenantId_Status_Id",
                table: "AppointmentPayments",
                columns: new[] { "TenantId", "Status", "Id" });

            migrationBuilder.CreateIndex(
                name: "UX_AppointmentPayments_Reference",
                table: "AppointmentPayments",
                columns: new[] { "TenantId", "Method", "ReferenceNumber" },
                unique: true,
                filter: "[ReferenceNumber] IS NOT NULL AND [Status] = 2");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_AppointmentPaymentId_TenantId",
                table: "PaymentRefunds",
                columns: new[] { "AppointmentPaymentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_TenantId",
                table: "PaymentRefunds",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentVerificationLogs_AppointmentPaymentId_TenantId",
                table: "PaymentVerificationLogs",
                columns: new[] { "AppointmentPaymentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentVerificationLogs_TenantId",
                table: "PaymentVerificationLogs",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaymentRefunds");

            migrationBuilder.DropTable(
                name: "PaymentVerificationLogs");

            migrationBuilder.DropTable(
                name: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "ConfirmWhenPaid",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "DepositDue",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "KeepsPayment",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "CancellationDeadlineHours",
                table: "AppointmentHolds");

            migrationBuilder.DropColumn(
                name: "DepositDue",
                table: "AppointmentHolds");

            migrationBuilder.DropColumn(
                name: "KeepDeposit",
                table: "AppointmentHolds");
        }
    }
}

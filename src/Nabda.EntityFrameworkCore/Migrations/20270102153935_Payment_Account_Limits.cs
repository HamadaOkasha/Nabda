using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Payment_Account_Limits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyLimit",
                table: "ClinicPaymentAccounts",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentAccountId",
                table: "AppointmentPayments",
                type: "int",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ClinicPaymentAccounts_Id_TenantId",
                table: "ClinicPaymentAccounts",
                columns: new[] { "Id", "TenantId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ClinicPaymentAccounts_MonthlyLimit",
                table: "ClinicPaymentAccounts",
                sql: "[MonthlyLimit] > 0");

            migrationBuilder.CreateIndex(
                name: "IX_AppointmentPayments_PaymentAccountId_TenantId_CreationTime",
                table: "AppointmentPayments",
                columns: new[] { "PaymentAccountId", "TenantId", "CreationTime" })
                .Annotation("SqlServer:Include", new[] { "Amount", "Status" });

            migrationBuilder.AddForeignKey(
                name: "FK_AppointmentPayments_ClinicPaymentAccounts_PaymentAccountId_TenantId",
                table: "AppointmentPayments",
                columns: new[] { "PaymentAccountId", "TenantId" },
                principalTable: "ClinicPaymentAccounts",
                principalColumns: new[] { "Id", "TenantId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AppointmentPayments_ClinicPaymentAccounts_PaymentAccountId_TenantId",
                table: "AppointmentPayments");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ClinicPaymentAccounts_Id_TenantId",
                table: "ClinicPaymentAccounts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ClinicPaymentAccounts_MonthlyLimit",
                table: "ClinicPaymentAccounts");

            migrationBuilder.DropIndex(
                name: "IX_AppointmentPayments_PaymentAccountId_TenantId_CreationTime",
                table: "AppointmentPayments");

            migrationBuilder.DropColumn(
                name: "MonthlyLimit",
                table: "ClinicPaymentAccounts");

            migrationBuilder.DropColumn(
                name: "PaymentAccountId",
                table: "AppointmentPayments");
        }
    }
}

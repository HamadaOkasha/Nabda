using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Added_WhatsApp_Backup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "CodeSeed",
                table: "OtpCodes",
                type: "varbinary(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SmsBackupAt",
                table: "OtpCodes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TenantId",
                table: "NotificationLogs",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OtpCodes_SmsBackupAt",
                table: "OtpCodes",
                column: "SmsBackupAt",
                filter: "[SmsBackupAt] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OtpCodes_SmsBackupAt",
                table: "OtpCodes");

            migrationBuilder.DropColumn(
                name: "CodeSeed",
                table: "OtpCodes");

            migrationBuilder.DropColumn(
                name: "SmsBackupAt",
                table: "OtpCodes");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "NotificationLogs");
        }
    }
}

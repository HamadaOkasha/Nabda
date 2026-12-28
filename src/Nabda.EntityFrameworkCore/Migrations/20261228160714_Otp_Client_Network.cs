using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Otp_Client_Network : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClientNetwork",
                table: "OtpCodes",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OtpCodes_ClientNetwork_CreationTime",
                table: "OtpCodes",
                columns: new[] { "ClientNetwork", "CreationTime" },
                filter: "[ClientNetwork] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OtpCodes_ClientNetwork_CreationTime",
                table: "OtpCodes");

            migrationBuilder.DropColumn(
                name: "ClientNetwork",
                table: "OtpCodes");
        }
    }
}

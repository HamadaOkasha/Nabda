using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class In_App_Notifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FollowUpRemindedAt",
                table: "Appointments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AbpUserNotifications_CreationTime",
                table: "AbpUserNotifications",
                column: "CreationTime");

            migrationBuilder.CreateIndex(
                name: "IX_AbpTenantNotifications_CreationTime",
                table: "AbpTenantNotifications",
                column: "CreationTime");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AbpUserNotifications_CreationTime",
                table: "AbpUserNotifications");

            migrationBuilder.DropIndex(
                name: "IX_AbpTenantNotifications_CreationTime",
                table: "AbpTenantNotifications");

            migrationBuilder.DropColumn(
                name: "FollowUpRemindedAt",
                table: "Appointments");
        }
    }
}

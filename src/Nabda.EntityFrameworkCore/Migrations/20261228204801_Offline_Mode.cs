using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Offline_Mode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OfflineNumber",
                table: "QueueEntries",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RegisteredDevices",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    PublicId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    PublicKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: true),
                    Code = table.Column<int>(type: "int", nullable: true),
                    CanBook = table.Column<bool>(type: "bit", nullable: false),
                    ApprovedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    WipedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastContactAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PendingCount = table.Column<int>(type: "int", nullable: false),
                    IgnoredCount = table.Column<int>(type: "int", nullable: false),
                    PackageIssuedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegisteredDevices", x => x.Id);
                    table.UniqueConstraint("AK_RegisteredDevices_Id_TenantId", x => new { x.Id, x.TenantId });
                    table.CheckConstraint("CK_RegisteredDevices_CanBook", "[CanBook] = 0 OR [BranchId] IS NOT NULL AND [Status] = 1");
                    table.CheckConstraint("CK_RegisteredDevices_Code", "[Code] BETWEEN 1 AND 99 OR [Code] IS NULL AND [Status] <> 1");
                    table.ForeignKey(
                        name: "FK_RegisteredDevices_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RegisteredDevices_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SyncOperations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    DeviceId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    ClientOperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    Type = table.Column<byte>(type: "tinyint", nullable: false),
                    ExecutedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PayloadHash = table.Column<byte[]>(type: "varbinary(32)", maxLength: 32, nullable: false),
                    Result = table.Column<byte>(type: "tinyint", nullable: false),
                    Reason = table.Column<byte>(type: "tinyint", nullable: false),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncOperations", x => x.Id);
                    table.UniqueConstraint("AK_SyncOperations_Id_TenantId", x => new { x.Id, x.TenantId });
                    table.ForeignKey(
                        name: "FK_SyncOperations_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SyncOperations_AbpUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AbpUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SyncOperations_Appointments_AppointmentId_TenantId",
                        columns: x => new { x.AppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SyncOperations_RegisteredDevices_DeviceId_TenantId",
                        columns: x => new { x.DeviceId, x.TenantId },
                        principalTable: "RegisteredDevices",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SyncConflicts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    SyncOperationId = table.Column<long>(type: "bigint", nullable: false),
                    IsMedical = table.Column<bool>(type: "bit", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: true),
                    BookingOperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    ResolvedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    ResolvedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncConflicts", x => x.Id);
                    table.CheckConstraint("CK_SyncConflicts_Resolved", "[Status] = 0 AND [ResolvedAt] IS NULL AND [PayloadJson] IS NOT NULL OR [Status] <> 0 AND [ResolvedAt] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_SyncConflicts_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SyncConflicts_AbpUsers_ResolvedByUserId",
                        column: x => x.ResolvedByUserId,
                        principalTable: "AbpUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SyncConflicts_Appointments_AppointmentId_TenantId",
                        columns: x => new { x.AppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SyncConflicts_SyncOperations_SyncOperationId_TenantId",
                        columns: x => new { x.SyncOperationId, x.TenantId },
                        principalTable: "SyncOperations",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QueueEntries_TenantId_QueueDate_ScheduleSessionId_OfflineNumber",
                table: "QueueEntries",
                columns: new[] { "TenantId", "QueueDate", "ScheduleSessionId", "OfflineNumber" },
                unique: true,
                filter: "[OfflineNumber] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredDevices_BranchId",
                table: "RegisteredDevices",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredDevices_CanBook",
                table: "RegisteredDevices",
                columns: new[] { "TenantId", "BranchId" },
                unique: true,
                filter: "[CanBook] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredDevices_PublicId",
                table: "RegisteredDevices",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RegisteredDevices_TenantId_Code",
                table: "RegisteredDevices",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[Code] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SyncConflicts_AppointmentId_TenantId",
                table: "SyncConflicts",
                columns: new[] { "AppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncConflicts_ResolvedByUserId",
                table: "SyncConflicts",
                column: "ResolvedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SyncConflicts_SyncOperationId",
                table: "SyncConflicts",
                column: "SyncOperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SyncConflicts_SyncOperationId_TenantId",
                table: "SyncConflicts",
                columns: new[] { "SyncOperationId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncConflicts_TenantId_Status",
                table: "SyncConflicts",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncOperations_AppointmentId_TenantId",
                table: "SyncOperations",
                columns: new[] { "AppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncOperations_ClientOperationId",
                table: "SyncOperations",
                columns: new[] { "TenantId", "ClientOperationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SyncOperations_DeviceId_TenantId",
                table: "SyncOperations",
                columns: new[] { "DeviceId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_SyncOperations_UserId",
                table: "SyncOperations",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SyncConflicts");

            migrationBuilder.DropTable(
                name: "SyncOperations");

            migrationBuilder.DropTable(
                name: "RegisteredDevices");

            migrationBuilder.DropIndex(
                name: "IX_QueueEntries_TenantId_QueueDate_ScheduleSessionId_OfflineNumber",
                table: "QueueEntries");

            migrationBuilder.DropColumn(
                name: "OfflineNumber",
                table: "QueueEntries");
        }
    }
}

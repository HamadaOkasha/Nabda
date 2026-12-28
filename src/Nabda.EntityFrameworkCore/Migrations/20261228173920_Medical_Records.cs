using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Medical_Records : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "TenantPatients",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DateOfBirth",
                table: "TenantPatients",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "Gender",
                table: "TenantPatients",
                type: "tinyint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OtherPhone",
                table: "TenantPatients",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "TenantPatients",
                type: "rowversion",
                rowVersion: true,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MedicalRecords",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    TenantPatientId = table.Column<long>(type: "bigint", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalRecords", x => x.Id);
                    table.UniqueConstraint("AK_MedicalRecords_Id_TenantId", x => new { x.Id, x.TenantId });
                    table.ForeignKey(
                        name: "FK_MedicalRecords_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MedicalRecords_TenantPatients_TenantPatientId_TenantId",
                        columns: x => new { x.TenantPatientId, x.TenantId },
                        principalTable: "TenantPatients",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MedicalVisits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    AppointmentId = table.Column<long>(type: "bigint", nullable: false),
                    TenantPatientId = table.Column<long>(type: "bigint", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    RecommendedFollowUpDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IsVoided = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalVisits", x => x.Id);
                    table.UniqueConstraint("AK_MedicalVisits_Id_TenantId", x => new { x.Id, x.TenantId });
                    table.ForeignKey(
                        name: "FK_MedicalVisits_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MedicalVisits_Appointments_AppointmentId_TenantId",
                        columns: x => new { x.AppointmentId, x.TenantId },
                        principalTable: "Appointments",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MedicalVisits_TenantPatients_TenantPatientId_TenantId",
                        columns: x => new { x.TenantPatientId, x.TenantId },
                        principalTable: "TenantPatients",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MedicalRecordVersions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    MedicalRecordId = table.Column<long>(type: "bigint", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    History = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    ChronicDiseases = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Allergies = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CurrentMedications = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalRecordVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MedicalRecordVersions_MedicalRecords_MedicalRecordId_TenantId",
                        columns: x => new { x.MedicalRecordId, x.TenantId },
                        principalTable: "MedicalRecords",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MedicalAttachments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    TenantPatientId = table.Column<long>(type: "bigint", nullable: false),
                    MedicalVisitId = table.Column<long>(type: "bigint", nullable: true),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RemovedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RemovedByUserId = table.Column<long>(type: "bigint", nullable: true),
                    RemovedReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalAttachments", x => x.Id);
                    table.CheckConstraint("CK_MedicalAttachments_Removed", "[RemovedAt] IS NULL OR ([RemovedByUserId] IS NOT NULL AND [RemovedReason] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_MedicalAttachments_AbpTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AbpTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MedicalAttachments_MedicalVisits_MedicalVisitId_TenantId",
                        columns: x => new { x.MedicalVisitId, x.TenantId },
                        principalTable: "MedicalVisits",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MedicalAttachments_StoredFiles_FileId",
                        column: x => x.FileId,
                        principalTable: "StoredFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MedicalAttachments_TenantPatients_TenantPatientId_TenantId",
                        columns: x => new { x.TenantPatientId, x.TenantId },
                        principalTable: "TenantPatients",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MedicalVisitVersions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    MedicalVisitId = table.Column<long>(type: "bigint", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    Complaint = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Diagnosis = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    Treatment = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    MedicinesJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Recommendations = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    RecommendedFollowUpDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IsVoided = table.Column<bool>(type: "bit", nullable: false),
                    VoidReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalVisitVersions", x => x.Id);
                    table.CheckConstraint("CK_MedicalVisitVersions_Voided", "[IsVoided] = 0 OR [VoidReason] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_MedicalVisitVersions_MedicalVisits_MedicalVisitId_TenantId",
                        columns: x => new { x.MedicalVisitId, x.TenantId },
                        principalTable: "MedicalVisits",
                        principalColumns: new[] { "Id", "TenantId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalAttachments_FileId",
                table: "MedicalAttachments",
                column: "FileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MedicalAttachments_MedicalVisitId_TenantId",
                table: "MedicalAttachments",
                columns: new[] { "MedicalVisitId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalAttachments_TenantId_TenantPatientId",
                table: "MedicalAttachments",
                columns: new[] { "TenantId", "TenantPatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalAttachments_TenantPatientId_TenantId",
                table: "MedicalAttachments",
                columns: new[] { "TenantPatientId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalRecords_TenantId_TenantPatientId",
                table: "MedicalRecords",
                columns: new[] { "TenantId", "TenantPatientId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MedicalRecords_TenantPatientId_TenantId",
                table: "MedicalRecords",
                columns: new[] { "TenantPatientId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalRecordVersions_MedicalRecordId_TenantId",
                table: "MedicalRecordVersions",
                columns: new[] { "MedicalRecordId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalRecordVersions_MedicalRecordId_VersionNumber",
                table: "MedicalRecordVersions",
                columns: new[] { "MedicalRecordId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MedicalVisits_AppointmentId_TenantId",
                table: "MedicalVisits",
                columns: new[] { "AppointmentId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalVisits_TenantId_AppointmentId",
                table: "MedicalVisits",
                columns: new[] { "TenantId", "AppointmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MedicalVisits_TenantId_TenantPatientId",
                table: "MedicalVisits",
                columns: new[] { "TenantId", "TenantPatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalVisits_TenantPatientId_TenantId",
                table: "MedicalVisits",
                columns: new[] { "TenantPatientId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalVisitVersions_MedicalVisitId_TenantId",
                table: "MedicalVisitVersions",
                columns: new[] { "MedicalVisitId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalVisitVersions_MedicalVisitId_VersionNumber",
                table: "MedicalVisitVersions",
                columns: new[] { "MedicalVisitId", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MedicalAttachments");

            migrationBuilder.DropTable(
                name: "MedicalRecordVersions");

            migrationBuilder.DropTable(
                name: "MedicalVisitVersions");

            migrationBuilder.DropTable(
                name: "MedicalRecords");

            migrationBuilder.DropTable(
                name: "MedicalVisits");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "TenantPatients");

            migrationBuilder.DropColumn(
                name: "DateOfBirth",
                table: "TenantPatients");

            migrationBuilder.DropColumn(
                name: "Gender",
                table: "TenantPatients");

            migrationBuilder.DropColumn(
                name: "OtherPhone",
                table: "TenantPatients");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "TenantPatients");
        }
    }
}

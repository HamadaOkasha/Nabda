using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Nabda.Migrations
{
    /// <inheritdoc />
    public partial class Added_DoctorSlugs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DoctorSlugs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DoctorId = table.Column<int>(type: "int", nullable: false),
                    Slug = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorUserId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoctorSlugs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DoctorSlugs_Doctors_DoctorId",
                        column: x => x.DoctorId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DoctorSlugs_DoctorId",
                table: "DoctorSlugs",
                column: "DoctorId");

            migrationBuilder.CreateIndex(
                name: "IX_DoctorSlugs_Slug",
                table: "DoctorSlugs",
                column: "Slug",
                unique: true);

            // The doctors who are there already, also deleted ones, whose link is not given away either
            migrationBuilder.Sql(
                "INSERT INTO DoctorSlugs (DoctorId, Slug, CreationTime) SELECT Id, Slug, CreationTime FROM Doctors");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DoctorSlugs");
        }
    }
}

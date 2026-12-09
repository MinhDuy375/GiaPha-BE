using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LacVietGenealogy.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFamilyHistoryDocumentsAndEventSchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AncestralHallId",
                table: "GalleryImages",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<int>(
                name: "CalendarType",
                table: "FamilyEvents",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsLunarLeapMonth",
                table: "FamilyEvents",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Location",
                table: "FamilyEvents",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "LunarDay",
                table: "FamilyEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LunarMonth",
                table: "FamilyEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LunarYear",
                table: "FamilyEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RecurrenceType",
                table: "FamilyEvents",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "FamilyDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    FamilyTreeId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Title = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Description = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    StoredFileName = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FileName = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ContentType = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FileSize = table.Column<long>(type: "bigint", nullable: true),
                    ExternalUrl = table.Column<string>(type: "varchar(2048)", maxLength: 2048, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsPublic = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreatedByName = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FamilyDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FamilyDocuments_FamilyTrees_FamilyTreeId",
                        column: x => x.FamilyTreeId,
                        principalTable: "FamilyTrees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "FamilyHistoryEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    FamilyTreeId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Title = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    StartDate = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EndDate = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Content = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FamilyHistoryEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FamilyHistoryEntries_FamilyTrees_FamilyTreeId",
                        column: x => x.FamilyTreeId,
                        principalTable: "FamilyTrees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_GalleryImages_AncestralHallId",
                table: "GalleryImages",
                column: "AncestralHallId");

            migrationBuilder.CreateIndex(
                name: "IX_FamilyDocuments_FamilyTreeId",
                table: "FamilyDocuments",
                column: "FamilyTreeId");

            migrationBuilder.CreateIndex(
                name: "IX_FamilyHistoryEntries_FamilyTreeId_SortOrder",
                table: "FamilyHistoryEntries",
                columns: new[] { "FamilyTreeId", "SortOrder" });

            migrationBuilder.AddForeignKey(
                name: "FK_GalleryImages_AncestralHalls_AncestralHallId",
                table: "GalleryImages",
                column: "AncestralHallId",
                principalTable: "AncestralHalls",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.Sql("UPDATE `FamilyEvents` SET `RecurrenceType` = 2 WHERE `IsRecurringYearly` = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_GalleryImages_AncestralHalls_AncestralHallId",
                table: "GalleryImages");

            migrationBuilder.DropTable(
                name: "FamilyDocuments");

            migrationBuilder.DropTable(
                name: "FamilyHistoryEntries");

            migrationBuilder.DropIndex(
                name: "IX_GalleryImages_AncestralHallId",
                table: "GalleryImages");

            migrationBuilder.DropColumn(
                name: "AncestralHallId",
                table: "GalleryImages");

            migrationBuilder.DropColumn(
                name: "CalendarType",
                table: "FamilyEvents");

            migrationBuilder.DropColumn(
                name: "IsLunarLeapMonth",
                table: "FamilyEvents");

            migrationBuilder.DropColumn(
                name: "Location",
                table: "FamilyEvents");

            migrationBuilder.DropColumn(
                name: "LunarDay",
                table: "FamilyEvents");

            migrationBuilder.DropColumn(
                name: "LunarMonth",
                table: "FamilyEvents");

            migrationBuilder.DropColumn(
                name: "LunarYear",
                table: "FamilyEvents");

            migrationBuilder.DropColumn(
                name: "RecurrenceType",
                table: "FamilyEvents");
        }
    }
}

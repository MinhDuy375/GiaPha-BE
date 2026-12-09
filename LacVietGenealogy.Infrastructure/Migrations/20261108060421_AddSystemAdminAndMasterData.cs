using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LacVietGenealogy.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSystemAdminAndMasterData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SystemRole",
                table: "Users",
                type: "varchar(30)",
                maxLength: 30,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "master_data",
                columns: table => new
                {
                    id = table.Column<ulong>(type: "bigint unsigned", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    DataKey = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false, collation: "utf8mb4_unicode_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TypeName = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false, collation: "utf8mb4_unicode_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Name = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false, collation: "utf8mb4_unicode_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DataValue = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false, collation: "utf8mb4_unicode_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    DataDescription = table.Column<string>(type: "varchar(191)", maxLength: 191, nullable: true, collation: "utf8mb4_unicode_ci")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    deleted_at = table.Column<DateTime>(type: "timestamp", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_master_data", x => x.id);
                })
                .Annotation("MySql:CharSet", "utf8mb4")
                .Annotation("Relational:Collation", "utf8mb4_unicode_ci");

            migrationBuilder.CreateIndex(
                name: "IX_master_data_DataKey_DataValue",
                table: "master_data",
                columns: new[] { "DataKey", "DataValue" });

            migrationBuilder.CreateIndex(
                name: "IX_master_data_DataKey_TypeName",
                table: "master_data",
                columns: new[] { "DataKey", "TypeName" });

            migrationBuilder.Sql("UPDATE `FamilyEvents` SET `EventType` = 'EVT001' WHERE `EventType` = 'birthday';");
            migrationBuilder.Sql("UPDATE `FamilyEvents` SET `EventType` = 'EVT002' WHERE `EventType` = 'death_anniversary';");
            migrationBuilder.Sql("UPDATE `FamilyEvents` SET `EventType` = 'EVT003' WHERE `EventType` = 'custom';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'KINH' WHERE `Ethnicity` = 'Kinh';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'TAY' WHERE `Ethnicity` = 'Tày';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'THAI' WHERE `Ethnicity` = 'Thái';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'MUONG' WHERE `Ethnicity` = 'Mường';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'KHMER' WHERE `Ethnicity` = 'Khmer';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'HOA' WHERE `Ethnicity` = 'Hoa';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'NUNG' WHERE `Ethnicity` = 'Nùng';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'MONG' WHERE `Ethnicity` = 'Mông';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'DAO' WHERE `Ethnicity` = 'Dao';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'GIA_RAI' WHERE `Ethnicity` = 'Gia Rai';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'E_DE' WHERE `Ethnicity` = 'Ê Đê';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'BA_NA' WHERE `Ethnicity` = 'Ba Na';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'CHAM' WHERE `Ethnicity` = 'Chăm';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE `FamilyEvents` SET `EventType` = 'birthday' WHERE `EventType` = 'EVT001';");
            migrationBuilder.Sql("UPDATE `FamilyEvents` SET `EventType` = 'death_anniversary' WHERE `EventType` = 'EVT002';");
            migrationBuilder.Sql("UPDATE `FamilyEvents` SET `EventType` = 'custom' WHERE `EventType` = 'EVT003';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Kinh' WHERE `Ethnicity` = 'KINH';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Tày' WHERE `Ethnicity` = 'TAY';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Thái' WHERE `Ethnicity` = 'THAI';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Mường' WHERE `Ethnicity` = 'MUONG';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Khmer' WHERE `Ethnicity` = 'KHMER';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Hoa' WHERE `Ethnicity` = 'HOA';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Nùng' WHERE `Ethnicity` = 'NUNG';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Mông' WHERE `Ethnicity` = 'MONG';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Dao' WHERE `Ethnicity` = 'DAO';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Gia Rai' WHERE `Ethnicity` = 'GIA_RAI';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Ê Đê' WHERE `Ethnicity` = 'E_DE';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Ba Na' WHERE `Ethnicity` = 'BA_NA';");
            migrationBuilder.Sql("UPDATE `FamilyTrees` SET `Ethnicity` = 'Chăm' WHERE `Ethnicity` = 'CHAM';");

            migrationBuilder.DropTable(
                name: "master_data");

            migrationBuilder.DropColumn(
                name: "SystemRole",
                table: "Users");
        }
    }
}

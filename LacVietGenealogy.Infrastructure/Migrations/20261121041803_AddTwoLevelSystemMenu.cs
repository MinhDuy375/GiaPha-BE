using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LacVietGenealogy.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTwoLevelSystemMenu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ParentId",
                table: "SystemMenus",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                table: "SystemMenus",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_SystemMenus_ParentId",
                table: "SystemMenus",
                column: "ParentId");

            migrationBuilder.AddForeignKey(
                name: "FK_SystemMenus_SystemMenus_ParentId",
                table: "SystemMenus",
                column: "ParentId",
                principalTable: "SystemMenus",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SystemMenus_SystemMenus_ParentId",
                table: "SystemMenus");

            migrationBuilder.DropIndex(
                name: "IX_SystemMenus_ParentId",
                table: "SystemMenus");

            migrationBuilder.DropColumn(
                name: "ParentId",
                table: "SystemMenus");

            migrationBuilder.DropColumn(
                name: "SortOrder",
                table: "SystemMenus");
        }
    }
}

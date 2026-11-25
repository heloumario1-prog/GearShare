using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Admin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogueRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Revision",
                table: "EquipmentCategories",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAtUtc",
                table: "EquipmentCategories",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SYSUTCDATETIME()");

            migrationBuilder.AddColumn<long>(
                name: "Revision",
                table: "Equipment",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAtUtc",
                table: "Equipment",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SYSUTCDATETIME()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Revision",
                table: "EquipmentCategories");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "EquipmentCategories");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "Equipment");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "Equipment");
        }
    }
}

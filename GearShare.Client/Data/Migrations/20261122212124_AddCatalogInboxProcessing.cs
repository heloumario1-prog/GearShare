using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Client.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCatalogInboxProcessing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ImageUrl",
                table: "Equipments",
                type: "nvarchar(2048)",
                maxLength: 2048,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "EquipmentCategories",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "CatalogSyncBatches",
                columns: table => new
                {
                    SyncRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceivedCategoryCount = table.Column<int>(type: "int", nullable: false),
                    ReceivedEquipmentCount = table.Column<int>(type: "int", nullable: false),
                    ExpectedCategoryCount = table.Column<int>(type: "int", nullable: true),
                    ExpectedEquipmentCount = table.Column<int>(type: "int", nullable: true),
                    FirstSeenAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogSyncBatches", x => x.SyncRequestId);
                });

            migrationBuilder.CreateTable(
                name: "CatalogSyncReceipts",
                columns: table => new
                {
                    SyncRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EntityKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    EntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogSyncReceipts", x => new { x.SyncRequestId, x.EntityKind, x.EntityId });
                });

            migrationBuilder.CreateTable(
                name: "DeferredEquipmentUpserts",
                columns: table => new
                {
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EquipmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    SyncRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EnvelopeJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DeferredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeferredEquipmentUpserts", x => x.MessageId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeferredEquipmentUpserts_CategoryId",
                table: "DeferredEquipmentUpserts",
                column: "CategoryId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CatalogSyncBatches");

            migrationBuilder.DropTable(
                name: "CatalogSyncReceipts");

            migrationBuilder.DropTable(
                name: "DeferredEquipmentUpserts");

            migrationBuilder.AlterColumn<string>(
                name: "ImageUrl",
                table: "Equipments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(2048)",
                oldMaxLength: 2048,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "EquipmentCategories",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000,
                oldNullable: true);
        }
    }
}

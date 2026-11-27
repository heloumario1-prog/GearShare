using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Admin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRentalCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Rentals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReservationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PickedUpAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReturnedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastChangedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PickedUpByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    PickedUpByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    PickupOperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PickupRequestHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rentals", x => x.Id);
                    table.CheckConstraint("CK_Rentals_LastChanged", "[LastChangedAtUtc] >= [PickedUpAtUtc]");
                    table.CheckConstraint("CK_Rentals_ReturnedAt", "([Status] = 'Returned' AND [ReturnedAtUtc] IS NOT NULL AND [ReturnedAtUtc] >= [PickedUpAtUtc]) OR ([Status] <> 'Returned' AND [ReturnedAtUtc] IS NULL)");
                    table.CheckConstraint("CK_Rentals_Status", "[Status] IN ('PickedUp', 'PartiallyReturned', 'Returned')");
                    table.ForeignKey(
                        name: "FK_Rentals_Reservations_ReservationId",
                        column: x => x.ReservationId,
                        principalTable: "Reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RentalItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RentalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReservationItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PickedUpQuantity = table.Column<int>(type: "int", nullable: false),
                    ReturnedQuantity = table.Column<int>(type: "int", nullable: false),
                    DamagedQuantity = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RentalItems", x => x.Id);
                    table.CheckConstraint("CK_RentalItems_DamagedQuantity", "[DamagedQuantity] >= 0 AND [DamagedQuantity] <= [ReturnedQuantity]");
                    table.CheckConstraint("CK_RentalItems_PickedUpQuantity", "[PickedUpQuantity] BETWEEN 1 AND 100000");
                    table.CheckConstraint("CK_RentalItems_ReturnedQuantity", "[ReturnedQuantity] >= 0 AND [ReturnedQuantity] <= [PickedUpQuantity]");
                    table.ForeignKey(
                        name: "FK_RentalItems_Rentals_RentalId",
                        column: x => x.RentalId,
                        principalTable: "Rentals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RentalItems_ReservationItems_ReservationItemId",
                        column: x => x.ReservationItemId,
                        principalTable: "ReservationItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RentalItems_RentalId",
                table: "RentalItems",
                column: "RentalId");

            migrationBuilder.CreateIndex(
                name: "IX_RentalItems_ReservationItemId",
                table: "RentalItems",
                column: "ReservationItemId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Rentals_PickupOperationId",
                table: "Rentals",
                column: "PickupOperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Rentals_ReservationId",
                table: "Rentals",
                column: "ReservationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Rentals_Status",
                table: "Rentals",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RentalItems");

            migrationBuilder.DropTable(
                name: "Rentals");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Admin.Data.Migrations
{
    /// <inheritdoc />
    public partial class LinkReservationsToAcceptedOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AcceptedOfferId",
                table: "Reservations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_AcceptedOfferId",
                table: "Reservations",
                column: "AcceptedOfferId",
                unique: true,
                filter: "[AcceptedOfferId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_RentalOffers_AcceptedOfferId",
                table: "Reservations",
                column: "AcceptedOfferId",
                principalTable: "RentalOffers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reservations_RentalOffers_AcceptedOfferId",
                table: "Reservations");

            migrationBuilder.DropIndex(
                name: "IX_Reservations_AcceptedOfferId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "AcceptedOfferId",
                table: "Reservations");
        }
    }
}

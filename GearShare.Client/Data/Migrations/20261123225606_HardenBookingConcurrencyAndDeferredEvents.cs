using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Client.Data.Migrations
{
    /// <inheritdoc />
    public partial class HardenBookingConcurrencyAndDeferredEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeferredBookingStatusChanges_BookingId_Revision",
                table: "DeferredBookingStatusChanges");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "RentalBookings",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<string>(
                name: "QuarantineReason",
                table: "DeferredBookingStatusChanges",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "QuarantinedAtUtc",
                table: "DeferredBookingStatusChanges",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeferredBookingStatusChanges_BookingId_Revision",
                table: "DeferredBookingStatusChanges",
                columns: new[] { "BookingId", "Revision" },
                unique: true,
                filter: "[QuarantinedAtUtc] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeferredBookingStatusChanges_BookingId_Revision",
                table: "DeferredBookingStatusChanges");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "RentalBookings");

            migrationBuilder.DropColumn(
                name: "QuarantineReason",
                table: "DeferredBookingStatusChanges");

            migrationBuilder.DropColumn(
                name: "QuarantinedAtUtc",
                table: "DeferredBookingStatusChanges");

            migrationBuilder.CreateIndex(
                name: "IX_DeferredBookingStatusChanges_BookingId_Revision",
                table: "DeferredBookingStatusChanges",
                columns: new[] { "BookingId", "Revision" });
        }
    }
}

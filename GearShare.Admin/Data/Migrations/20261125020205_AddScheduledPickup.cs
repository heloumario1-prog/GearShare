using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Admin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddScheduledPickup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ScheduledPickupAtUtc",
                table: "Reservations",
                type: "datetimeoffset",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ScheduledPickupAtUtc",
                table: "Reservations");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Admin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CancellationCorrelationId",
                table: "Reservations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancellationDecidedAtUtc",
                table: "Reservations",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancellationDecisionReason",
                table: "Reservations",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancellationRequestMessageId",
                table: "Reservations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancellationRequestReason",
                table: "Reservations",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancellationRequestedAtUtc",
                table: "Reservations",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReviewedByUserId",
                table: "Reservations",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancellationCorrelationId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "CancellationDecidedAtUtc",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "CancellationDecisionReason",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "CancellationRequestMessageId",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "CancellationRequestReason",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "CancellationRequestedAtUtc",
                table: "Reservations");

            migrationBuilder.DropColumn(
                name: "CancellationReviewedByUserId",
                table: "Reservations");
        }
    }
}

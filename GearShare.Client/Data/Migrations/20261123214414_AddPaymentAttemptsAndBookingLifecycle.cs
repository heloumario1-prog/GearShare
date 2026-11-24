using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Client.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentAttemptsAndBookingLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "StatusChangedAtUtc",
                table: "RentalBookings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                table: "RentalBookings",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DeferredBookingStatusChanges",
                columns: table => new
                {
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    EnvelopeJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeferredBookingStatusChanges", x => x.MessageId);
                });

            migrationBuilder.CreateTable(
                name: "RentalPaymentAttempts",
                columns: table => new
                {
                    PaymentAttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OutboxMessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Outcome = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RentalPaymentAttempts", x => x.PaymentAttemptId);
                    table.CheckConstraint("CK_RentalPaymentAttempts_Amount", "[Amount] > 0");
                    table.ForeignKey(
                        name: "FK_RentalPaymentAttempts_RentalBookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "RentalBookings",
                        principalColumn: "BookingId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeferredBookingStatusChanges_BookingId_Revision",
                table: "DeferredBookingStatusChanges",
                columns: new[] { "BookingId", "Revision" });

            migrationBuilder.CreateIndex(
                name: "IX_RentalPaymentAttempts_BookingId",
                table: "RentalPaymentAttempts",
                column: "BookingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RentalPaymentAttempts_OutboxMessageId",
                table: "RentalPaymentAttempts",
                column: "OutboxMessageId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeferredBookingStatusChanges");

            migrationBuilder.DropTable(
                name: "RentalPaymentAttempts");

            migrationBuilder.DropColumn(
                name: "StatusChangedAtUtc",
                table: "RentalBookings");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                table: "RentalBookings");
        }
    }
}

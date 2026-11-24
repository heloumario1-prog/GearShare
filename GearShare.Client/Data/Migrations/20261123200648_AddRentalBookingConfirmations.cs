using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Client.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRentalBookingConfirmations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BookingRejectionReason",
                table: "RentalInquiries",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RentalBookings",
                columns: table => new
                {
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InquiryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Total = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    ConfirmedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PaymentDueAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RentalBookings", x => x.BookingId);
                    table.CheckConstraint("CK_RentalBookings_Revision", "[Revision] >= 1");
                    table.ForeignKey(
                        name: "FK_RentalBookings_RentalInquiries_InquiryId",
                        column: x => x.InquiryId,
                        principalTable: "RentalInquiries",
                        principalColumn: "InquiryId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RentalBookings_RentalOffers_OfferId",
                        column: x => x.OfferId,
                        principalTable: "RentalOffers",
                        principalColumn: "OfferId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RentalBookingLines",
                columns: table => new
                {
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EquipmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EquipmentName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    EquipmentSku = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Quantity = table.Column<int>(type: "int", nullable: false),
                    DailyRate = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LineTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RentalBookingLines", x => new { x.BookingId, x.EquipmentId });
                    table.CheckConstraint("CK_RentalBookingLines_Quantity", "[Quantity] > 0");
                    table.ForeignKey(
                        name: "FK_RentalBookingLines_RentalBookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "RentalBookings",
                        principalColumn: "BookingId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RentalBookings_InquiryId",
                table: "RentalBookings",
                column: "InquiryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RentalBookings_OfferId",
                table: "RentalBookings",
                column: "OfferId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RentalBookingLines");

            migrationBuilder.DropTable(
                name: "RentalBookings");

            migrationBuilder.DropColumn(
                name: "BookingRejectionReason",
                table: "RentalInquiries");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Client.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDeferredRentalStatusRecovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DeferredRentalStatusChanges",
                columns: table => new
                {
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    EnvelopeJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    QuarantinedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    QuarantineReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeferredRentalStatusChanges", x => x.MessageId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeferredRentalStatusChanges_BookingId_Revision",
                table: "DeferredRentalStatusChanges",
                columns: new[] { "BookingId", "Revision" },
                unique: true,
                filter: "[QuarantinedAtUtc] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeferredRentalStatusChanges");
        }
    }
}

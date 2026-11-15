using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Admin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRentalReturnHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RentalReturns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RentalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReturnedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReceivedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ReceivedByName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RentalReturns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RentalReturns_Rentals_RentalId",
                        column: x => x.RentalId,
                        principalTable: "Rentals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RentalReturnItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RentalReturnId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RentalItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReturnedQuantity = table.Column<int>(type: "int", nullable: false),
                    DamagedQuantity = table.Column<int>(type: "int", nullable: false),
                    InspectionNotes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RentalReturnItems", x => x.Id);
                    table.CheckConstraint("CK_RentalReturnItems_DamagedQuantity", "[DamagedQuantity] >= 0 AND [DamagedQuantity] <= [ReturnedQuantity]");
                    table.CheckConstraint("CK_RentalReturnItems_DamageNotes", "[DamagedQuantity] = 0 OR ([InspectionNotes] IS NOT NULL AND LEN(LTRIM(RTRIM([InspectionNotes]))) > 0)");
                    table.CheckConstraint("CK_RentalReturnItems_ReturnedQuantity", "[ReturnedQuantity] BETWEEN 1 AND 100000");
                    table.ForeignKey(
                        name: "FK_RentalReturnItems_RentalItems_RentalItemId",
                        column: x => x.RentalItemId,
                        principalTable: "RentalItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RentalReturnItems_RentalReturns_RentalReturnId",
                        column: x => x.RentalReturnId,
                        principalTable: "RentalReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RentalReturnItems_RentalItemId",
                table: "RentalReturnItems",
                column: "RentalItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RentalReturnItems_RentalReturnId_RentalItemId",
                table: "RentalReturnItems",
                columns: new[] { "RentalReturnId", "RentalItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RentalReturns_OperationId",
                table: "RentalReturns",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RentalReturns_RentalId_ReturnedAtUtc",
                table: "RentalReturns",
                columns: new[] { "RentalId", "ReturnedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RentalReturnItems");

            migrationBuilder.DropTable(
                name: "RentalReturns");
        }
    }
}

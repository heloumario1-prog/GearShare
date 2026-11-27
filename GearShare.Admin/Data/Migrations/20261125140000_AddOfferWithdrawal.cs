using GearShare.Admin.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GearShare.Admin.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261125140000_AddOfferWithdrawal")]
public sealed class AddOfferWithdrawal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "WithdrawnAtUtc",
            table: "RentalOffers",
            type: "datetimeoffset",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "WithdrawnAtUtc",
            table: "RentalOffers");
    }
}

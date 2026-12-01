using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace GearShare.Client.Data.Migrations;

public partial class AddCustomerNotifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Notifications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CustomerId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                InquiryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                ReadAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_Notifications", x => x.Id));
        migrationBuilder.CreateIndex("IX_Notifications_CustomerId_ReadAtUtc_CreatedAtUtc",
            "Notifications", new[] { "CustomerId", "ReadAtUtc", "CreatedAtUtc" });
    }
    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("Notifications");
}

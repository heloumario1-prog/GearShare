using System;
using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace GearShare.Admin.Data.Migrations;
public partial class AddStaffNotifications : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("Notifications", table => new
        {
            Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
            CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
        }, constraints: table => table.PrimaryKey("PK_Notifications", x => x.Id));
        migrationBuilder.CreateIndex("IX_Notifications_CreatedAtUtc", "Notifications", "CreatedAtUtc");
        migrationBuilder.CreateTable("NotificationReads", table => new
        {
            NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_NotificationReads", x => new { x.NotificationId, x.UserId });
            table.ForeignKey("FK_NotificationReads_Notifications_NotificationId", x => x.NotificationId, "Notifications", "Id", onDelete: ReferentialAction.Cascade);
        });
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("NotificationReads");
        migrationBuilder.DropTable("Notifications");
    }
}

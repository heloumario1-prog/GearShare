using System.Net;
using GearShare.Admin.Models;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class DashboardHttpTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    [Theory]
    [InlineData("Admin")]
    [InlineData("Staff")]
    [InlineData("Manager")]
    public async Task Dashboard_lists_new_customer_requests_in_the_live_panel(string role)
    {
        var name = "Dashboard customer " + Guid.NewGuid().ToString("N")[..8];
        await using (var db = sql.Context())
        {
            var category = new EquipmentCategory { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString("N") };
            var e = new Equipment { Id = Guid.NewGuid(), SKU = Guid.NewGuid().ToString("N"), Name = "Dash Camera", Category = category, TotalQuantity = 3, DailyPrice = 10m };
            var r = new Reservation
            {
                Id = Guid.NewGuid(), CustomerId = "dash", CustomerName = name, CustomerEmail = "dash@example.test",
                StartDate = new DateOnly(2027, 1, 10), EndDate = new DateOnly(2027, 1, 12),
                Status = ReservationStatus.Requested, CreatedAtUtc = DateTimeOffset.UtcNow
            };
            r.Items.Add(new ReservationItem { Id = Guid.NewGuid(), EquipmentId = e.Id, EquipmentName = e.Name, EquipmentSKU = e.SKU, Quantity = 2 });
            db.AddRange(e, r);
            await db.SaveChangesAsync();
        }

        using var host = sql.Host(); using var client = host.Client(role);
        using var response = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Contains("data-dashboard-reservations", html);
        Assert.Contains("Rental activity", html);
        Assert.Contains(name, html);
        // Razor HTML-encodes the multiplication sign.
        Assert.Contains("Dash Camera &#xD7; 2", html);
    }
}

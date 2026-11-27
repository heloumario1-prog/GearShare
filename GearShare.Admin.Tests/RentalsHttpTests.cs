using System.Net;
using System.Text.RegularExpressions;
using GearShare.Admin.Models;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class RentalsHttpTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    [Fact]
    public async Task Staff_can_pick_up_render_rental_and_submit_partial_then_full_return()
    {
        const string inspectionNotes = "Lens housing cracked <check> & test";
        var reservation = await SeedPaidReservation();
        using var host = sql.Host();
        using var client = host.Client("Staff");

        var reservationHtml = await client.GetStringAsync($"/Reservations/Details/{reservation.Id}");
        Assert.Contains("Record equipment pickup", reservationHtml);
        var token = ExtractToken(reservationHtml);
        var operationId = Guid.NewGuid();
        var pickup = await client.PostAsync($"/Rentals/Pickup/{reservation.Id}", Form(token,
            ("operationId", operationId.ToString())));
        Assert.Equal(HttpStatusCode.Redirect, pickup.StatusCode);
        var location = Assert.IsType<Uri>(pickup.Headers.Location);
        Assert.StartsWith("/Rentals/Details/", location.OriginalString);
        var rentalId = Guid.Parse(location.OriginalString.Split('/').Last());

        var listHtml = await client.GetStringAsync("/Rentals");
        Assert.Contains("HTTP rental customer", listHtml);
        Assert.Contains(rentalId.ToString(), listHtml);

        var details = await client.GetStringAsync(location);
        Assert.Contains("Rental details", details);
        Assert.Contains("HTTP camera", details);
        Assert.Contains("name=\"items[0].RentalItemId\"", details);
        Assert.Contains("name=\"__RequestVerificationToken\"", details);
        Assert.Contains("Return history", details);

        var itemId = Guid.Parse(Regex.Match(details,
            "name=\"items\\[0\\]\\.RentalItemId\" value=\"([^\"]+)\"").Groups[1].Value);
        var returnToken = ExtractToken(details);
        var partialOperation = Guid.NewGuid();
        var partial = await client.PostAsync($"/Rentals/Return/{rentalId}", Form(returnToken,
            ("operationId", partialOperation.ToString()), ("items[0].RentalItemId", itemId.ToString()),
            ("items[0].ReturnedQuantity", "1"), ("items[0].DamagedQuantity", "1"),
            ("items[0].InspectionNotes", inspectionNotes)));
        Assert.Equal(HttpStatusCode.Redirect, partial.StatusCode);

        await using (var db = sql.Context())
        {
            var rental = await db.Rentals.Include(r => r.Items).SingleAsync(r => r.Id == rentalId);
            var line = Assert.Single(rental.Items);
            Assert.Equal(RentalStatus.PartiallyReturned, rental.Status);
            Assert.Equal(1, line.ReturnedQuantity);
            Assert.Equal(1, line.OutstandingQuantity);
            Assert.Equal(1, line.DamagedQuantity);
            var history = await db.RentalReturns.Include(r => r.Items).SingleAsync(r => r.OperationId == partialOperation);
            Assert.Equal(inspectionNotes, Assert.Single(history.Items).InspectionNotes);
        }

        details = await client.GetStringAsync($"/Rentals/Details/{rentalId}");
        Assert.Matches(@"<li>HTTP camera: 1 returned, 1 damaged\s*<span> — Lens housing cracked &lt;check&gt; &amp; test</span>\s*</li>", details);
        Assert.DoesNotContain(inspectionNotes, details);
        Assert.DoesNotContain("@if", details);
        returnToken = ExtractToken(details);
        var full = await client.PostAsync($"/Rentals/Return/{rentalId}", Form(returnToken,
            ("operationId", Guid.NewGuid().ToString()), ("items[0].RentalItemId", itemId.ToString()),
            ("items[0].ReturnedQuantity", "1"), ("items[0].DamagedQuantity", "0"),
            ("items[0].InspectionNotes", "")));
        Assert.Equal(HttpStatusCode.Redirect, full.StatusCode);

        details = await client.GetStringAsync($"/Rentals/Details/{rentalId}");
        Assert.Contains("All equipment returned successfully.", details);
        Assert.Matches(@"<li>HTTP camera: 1 returned, 0 damaged\s*</li>", details);
        Assert.DoesNotContain("@if", details);
        Assert.Contains("Returned", details);
        Assert.DoesNotContain("name=\"items[0].ReturnedQuantity\"", details);
        await using var verify = sql.Context();
        Assert.Equal(RentalStatus.Returned, (await verify.Rentals.SingleAsync(r => r.Id == rentalId)).Status);
        Assert.Equal(2, await verify.RentalReturns.CountAsync(r => r.RentalId == rentalId));
    }

    private async Task<Reservation> SeedPaidReservation()
    {
        await using var db = sql.Context();
        var equipment = new Equipment
        {
            Id = Guid.NewGuid(), SKU = "SKU" + Guid.NewGuid().ToString("N"), Name = "HTTP camera",
            Category = new EquipmentCategory { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString("N") },
            TotalQuantity = 5, DailyPrice = 15m
        };
        var reservation = new Reservation
        {
            Id = Guid.NewGuid(), CustomerId = "http-test", CustomerName = "HTTP rental customer",
            CustomerEmail = "rental@example.test", StartDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1),
            EndDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2), Status = ReservationStatus.Approved,
            BookingStatus = GearShare.Contracts.BookingStatus.Paid, ApprovedTotal = 45m,
            ReviewedAtUtc = DateTimeOffset.UtcNow.AddDays(-2),
            Items = new List<ReservationItem>
            {
                new() { Id = Guid.NewGuid(), Equipment = equipment, EquipmentName = equipment.Name,
                    EquipmentSKU = equipment.SKU, Quantity = 2, ApprovedDailyPrice = 15m }
            }
        };
        db.Add(reservation);
        await db.SaveChangesAsync();
        return reservation;
    }

    private static string ExtractToken(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, "Expected rendered form antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static FormUrlEncodedContent Form(string token, params (string Key, string Value)[] values)
    {
        var fields = values.ToDictionary(x => x.Key, x => x.Value);
        fields["__RequestVerificationToken"] = token;
        return new FormUrlEncodedContent(fields);
    }
}

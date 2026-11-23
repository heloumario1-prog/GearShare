using System.Text.Json;
using GearShare.Admin.Models;
using GearShare.Admin.Services;
using GearShare.Contracts;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class RentalOfferTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    [Fact]
    public async Task Partial_offer_saves_the_exact_quantities_rates_and_total()
    {
        // Arrange two cameras at $25 per camera per day.
        await using var db = sql.Context();

        var category = new EquipmentCategory
        {
            Id = Guid.NewGuid(),
            Name = "Test photography equipment",
            IsActive = true
        };

        var camera = new Equipment
        {
            Id = Guid.NewGuid(),
            SKU = "TEST-CAMERA",
            Name = "Test camera",
            Category = category,
            TotalQuantity = 2,
            DailyPrice = 25m,
            Currency = "USD",
            IsActive = true
        };

        db.Equipment.Add(camera);
        await db.SaveChangesAsync();

        var startDate = DateOnly.FromDateTime(DateTime.Today).AddDays(10);
        var inquiry = new RentalInquiryRequested(
            Guid.NewGuid(),
            "test-customer",
            "Test Customer",
            "test@example.test",
            startDate,
            startDate.AddDays(2),
            new[] { new RentalInquiryItem(camera.Id, 3) });

        var supplier = new SimulatedSupplierAdapter(
            new EquipmentAvailabilityService(db), db);
        var service = new RentalOfferService(supplier, db);

        // Ask for three cameras and check the 15-minute offer window.
        var before = DateTimeOffset.UtcNow;
        var decision = await service.PrepareAsync(inquiry);
        var after = DateTimeOffset.UtcNow;

        Assert.Null(decision.Rejection);
        var offer = Assert.IsType<RentalOfferPrepared>(decision.Offer);
        Assert.InRange(
            offer.ExpiresAtUtc,
            before.AddMinutes(15),
            after.AddMinutes(15));

        // A fresh context proves the offer was written to the database.
        await using var readDb = sql.Context();
        var saved = await readDb.RentalOffers.FindAsync(offer.OfferId);

        Assert.NotNull(saved);
        Assert.Equal(inquiry.InquiryId, saved.InquiryId);
        Assert.Equal(offer.ExpiresAtUtc, saved.ExpiresAtUtc);

        var snapshot = Assert.IsType<RentalOfferPrepared>(
            JsonSerializer.Deserialize<RentalOfferPrepared>(
                saved.OfferJson, MessagingJson.CreateOptions()));

        Assert.Equal(offer.OfferId, snapshot.OfferId);
        Assert.Equal(100m, snapshot.Total);
        Assert.Equal("USD", snapshot.Currency);

        var offered = Assert.Single(snapshot.OfferedItems);
        Assert.Equal(camera.Id, offered.EquipmentId);
        Assert.Equal(3, offered.RequestedQuantity);
        Assert.Equal(2, offered.OfferedQuantity);
        Assert.Equal(25m, offered.DailyRate);
        Assert.Equal(100m, offered.LineTotal);

        var missing = Assert.Single(snapshot.MissingItems);
        Assert.Equal(camera.Id, missing.EquipmentId);
        Assert.Equal(1, missing.MissingQuantity);
    }
}
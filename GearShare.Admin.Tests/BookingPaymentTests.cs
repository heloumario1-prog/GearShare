using GearShare.Admin.Models;
using GearShare.Admin.Services;
using GearShare.Admin.Services.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class BookingPaymentTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    [Fact]
    public async Task Reservation_pages_show_awaiting_payment_then_paid_after_inbox_processing()
    {
        var reservation = await SeedBooking();
        using var host = sql.Host();
        using var client = host.Client("Staff");
        var line = Assert.Single(reservation.Items);
        string[] pages = [$"/Reservations?search={line.EquipmentSKU}", $"/Reservations/Details/{reservation.Id}"];
        var deadline = reservation.PaymentDueAtUtc!.Value.ToUniversalTime().ToString("dd MMM yyyy HH:mm 'UTC'");

        foreach (var page in pages)
        {
            var html = await client.GetStringAsync(page);
            Assert.Contains("Approval status", html);
            Assert.Contains("Booking status", html);
            Assert.Matches(@"<span class=""badge bg-success"">\s*Approved\s*</span>", html);
            Assert.Contains("<span class=\"badge bg-warning text-dark\">Awaiting Payment</span>", html);
            Assert.Contains("Payment deadline", html);
            Assert.Contains(deadline, html);
            Assert.DoesNotContain("<span class=\"badge bg-success\">Paid</span>", html);
        }

        var payment = new PaymentResultRecorded(reservation.Id, Guid.NewGuid(), PaymentOutcome.Succeeded, 12m, "USD");
        var envelope = MessageEnvelopes.Create(MessageTypes.PaymentResultRecorded, payment, reservation.Id);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<AdminInboxProcessor>();
            await processor.ProcessAsync(MessageTypes.PaymentResultRecorded,
                JsonSerializer.Serialize(envelope, MessagingJson.CreateOptions()));
        }

        foreach (var page in pages)
        {
            var html = await client.GetStringAsync(page);
            Assert.Matches(@"<span class=""badge bg-success"">\s*Approved\s*</span>", html);
            Assert.Contains("<span class=\"badge bg-success\">Paid</span>", html);
            Assert.DoesNotContain("Awaiting Payment", html);
        }
    }

    [Fact]
    public async Task Failed_payment_cancels_booking_and_duplicate_attempt_is_ignored()
    {
        var reservation = await SeedBooking();
        var attempt = Guid.NewGuid();
        await Process(reservation.Id, attempt, PaymentOutcome.Failed);
        await Process(reservation.Id, attempt, PaymentOutcome.Failed);
        await using var db = sql.Context();
        var saved = await db.Reservations.SingleAsync(r => r.Id == reservation.Id);
        Assert.Equal(BookingStatus.Cancelled, saved.BookingStatus);
        Assert.Equal(2, saved.BookingRevision);
        Assert.Single(await db.BookingPaymentRecords.Where(p => p.BookingId == reservation.Id).ToListAsync());
        Assert.Single(await db.OutboxMessages.Where(m =>
            m.MessageType == MessageTypes.BookingStatusChanged && m.CorrelationId == reservation.Id).ToListAsync());
        var line = await db.ReservationItems.SingleAsync(i => i.ReservationId == reservation.Id);
        var availability = await new EquipmentAvailabilityService(db).GetAsync(line.EquipmentId, reservation.StartDate, reservation.EndDate);
        Assert.Equal(5, availability.AvailableQuantity);
    }

    [Fact]
    public async Task Expiration_resolves_pending_cancellation_and_queues_rejection()
    {
        var reservation = await SeedBooking();
        await using var db = sql.Context();
        var booking = await db.Reservations.SingleAsync(r => r.Id == reservation.Id);
        booking.PaymentDueAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
        booking.CancellationRequestedAtUtc = DateTimeOffset.UtcNow.AddHours(-30);
        booking.CancellationCorrelationId = Guid.NewGuid();
        booking.CancellationRequestMessageId = Guid.NewGuid();
        var service = new BookingPaymentService(db, new CatalogueEventService(db));
        service.Expire(booking, reservation.Id);
        await db.SaveChangesAsync();
        Assert.Equal(BookingStatus.Expired, booking.BookingStatus);
        Assert.NotNull(booking.CancellationDecidedAtUtc);
        Assert.Contains("expired", booking.CancellationDecisionReason!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(await db.OutboxMessages.ToListAsync(), m => m.MessageType == MessageTypes.RentalCancellationRejected);
    }

    [Fact]
    public async Task Late_success_is_recorded_for_reconciliation_without_reopening_booking()
    {
        var reservation = await SeedBooking(BookingStatus.Expired);
        await Process(reservation.Id, Guid.NewGuid(), PaymentOutcome.Succeeded);
        await using var db = sql.Context();
        Assert.Equal(BookingStatus.Expired, (await db.Reservations.SingleAsync(r => r.Id == reservation.Id)).BookingStatus);
        var payment = Assert.Single(await db.BookingPaymentRecords.Where(p => p.BookingId == reservation.Id).ToListAsync());
        Assert.True(payment.RequiresReconciliation);
    }

    [Fact]
    public async Task Second_distinct_success_is_marked_for_reconciliation()
    {
        var reservation = await SeedBooking();
        await Process(reservation.Id, Guid.NewGuid(), PaymentOutcome.Succeeded);
        await Process(reservation.Id, Guid.NewGuid(), PaymentOutcome.Succeeded);
        await using var db = sql.Context();
        Assert.Equal(2, await db.BookingPaymentRecords.CountAsync(p => p.BookingId == reservation.Id));
        Assert.Single(await db.BookingPaymentRecords.Where(p => p.BookingId == reservation.Id && p.RequiresReconciliation).ToListAsync());
    }

    private async Task Process(Guid bookingId, Guid attemptId, PaymentOutcome outcome)
    {
        await using var db = sql.Context();
        var payload = new PaymentResultRecorded(bookingId, attemptId, outcome, 12m, "USD");
        var envelope = MessageEnvelopes.Create(MessageTypes.PaymentResultRecorded, payload, bookingId);
        await new BookingPaymentService(db, new CatalogueEventService(db)).ProcessAsync(envelope);
        await db.SaveChangesAsync();
    }

    private async Task<Reservation> SeedBooking(BookingStatus status = BookingStatus.AwaitingPayment)
    {
        await using var db = sql.Context();
        var category = new EquipmentCategory { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString("N") };
        var equipment = new Equipment { Id = Guid.NewGuid(), SKU = Guid.NewGuid().ToString("N"), Name = "Payment test", Category = category, TotalQuantity = 5, DailyPrice = 12m };
        var reservation = new Reservation { Id = Guid.NewGuid(), CustomerId = "test", CustomerName = "Test", CustomerEmail = "test@example.test", StartDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1), EndDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2), Status = status == BookingStatus.AwaitingPayment ? ReservationStatus.Approved : ReservationStatus.Cancelled, BookingStatus = status, BookingRevision = status == BookingStatus.AwaitingPayment ? 1 : 2, ApprovedTotal = 12m, PaymentDueAtUtc = DateTimeOffset.UtcNow.AddMinutes(20), ReviewedAtUtc = DateTimeOffset.UtcNow, Items = new List<ReservationItem> { new() { Id = Guid.NewGuid(), Equipment = equipment, EquipmentName = equipment.Name, EquipmentSKU = equipment.SKU, Quantity = 2, ApprovedDailyPrice = 12m } } };
        db.Add(reservation);
        await db.SaveChangesAsync();
        return reservation;
    }
}

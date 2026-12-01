using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Hubs;
using GearShare.Client.Models;
using GearShare.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Services;

public sealed class RentalNotificationService(
    ApplicationDbContext db, IHubContext<RentalNotificationHub> hub)
{
    public async Task<string?> PersistAsync(string routingKey, ReadOnlyMemory<byte> body, CancellationToken ct)
    {
        if (!routingKey.StartsWith("admin.rental.", StringComparison.Ordinal)) return null;
        using var json = JsonDocument.Parse(body);
        var id = json.RootElement.GetProperty("messageId").GetGuid();
        var payload = json.RootElement.GetProperty("payload");
        // Only events recorded by the business inbox are eligible.
        if (!await db.InboxMessages.AsNoTracking().AnyAsync(x => x.MessageId == id, ct)) return null;
        var existing = await db.Notifications.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (existing != null) return existing.CustomerId;
        Guid inquiryId = Guid.Empty;
        if (payload.TryGetProperty("bookingId", out var booking) && booking.TryGetGuid(out var bookingId))
            inquiryId = await db.RentalBookings.AsNoTracking().Where(x => x.BookingId == bookingId)
                .Select(x => x.InquiryId).SingleOrDefaultAsync(ct);
        if (inquiryId == Guid.Empty && payload.TryGetProperty("inquiryId", out var inquiry))
            inquiry.TryGetGuid(out inquiryId);
        var customerId = await db.RentalInquiries.AsNoTracking().Where(x => x.InquiryId == inquiryId)
            .Select(x => x.CustomerId).SingleOrDefaultAsync(ct);
        if (string.IsNullOrEmpty(customerId)) return null;
        // These are event notices, not assertions of current state. Deferred or
        // stale events may be recorded; the linked inquiry is authoritative.
        var title = routingKey switch
        {
            RoutingKeys.RentalOfferPrepared => "Rental offer update",
            RoutingKeys.RentalInquiryRejected => "Inquiry decision received",
            RoutingKeys.RentalBookingConfirmed => "Booking confirmation received",
            RoutingKeys.RentalBookingRejected => "Booking decision received",
            RoutingKeys.RentalCancellationRejected => "Cancellation decision received",
            RoutingKeys.RentalReservationWithdrawalResolved => "Withdrawal decision received",
            RoutingKeys.BookingStatusChanged => "Booking or payment status update",
            RoutingKeys.RentalStatusChanged => "Pickup or return status update",
            _ => "Rental update"
        };
        db.Notifications.Add(new CustomerNotification
        {
            Id = id, CustomerId = customerId, InquiryId = inquiryId,
            Title = title, Message = "Open your inquiry to see the latest confirmed details.",
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return customerId;
    }

    public Task NotifyAsync(string customerId, CancellationToken ct)
        => hub.Clients.User(customerId).SendAsync("RentalChanged", ct);
}

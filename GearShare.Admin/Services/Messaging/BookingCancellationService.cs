using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services.Messaging;

public sealed class BookingCancellationService(ApplicationDbContext context, CatalogueEventService events)
{
    public async Task ProcessAsync(MessageEnvelope<RentalCancellationRequested> envelope, CancellationToken ct = default)
    {
        var request = envelope.Payload;
        if (request.BookingId == Guid.Empty) throw new ArgumentException("Invalid booking ID.");
        var booking = await context.Reservations.SingleOrDefaultAsync(r => r.Id == request.BookingId, ct);
        var reason = request.Reason?.Trim();
        if (booking?.CancellationRequestedAtUtc != null && booking.CancellationDecidedAtUtc == null)
            return; // Keep the original pending request.
        string? error = reason?.Length > 1000 ? "Cancellation reason is too long." : null;
        if (error == null)
            error = await EligibilityErrorAsync(booking, envelope.OccurredAtUtc, ct);
        if (error != null)
        {
            Reject(request.BookingId, envelope.CorrelationId, error);
            return;
        }
        booking!.CancellationRequestMessageId = envelope.MessageId;
        booking.CancellationCorrelationId = envelope.CorrelationId;
        booking.CancellationRequestedAtUtc = envelope.OccurredAtUtc;
        booking.CancellationRequestReason = reason;
        booking.CancellationDecidedAtUtc = null;
        booking.CancellationDecisionReason = null;
        booking.CancellationReviewedByUserId = null;
    }

    public async Task<string?> EligibilityErrorAsync(Reservation? booking, DateTimeOffset requestedAt, CancellationToken ct = default)
    {
        if (booking == null || !booking.AcceptedOfferId.HasValue || booking.Status != ReservationStatus.Approved ||
            (booking.BookingStatus != BookingStatus.Paid && booking.BookingStatus != BookingStatus.AwaitingPayment))
            return "Booking is not eligible for cancellation.";
        if (!booking.ScheduledPickupAtUtc.HasValue)
            return "Contact Admin for assistance with this legacy booking.";
        if (!booking.ReviewedAtUtc.HasValue)
            return "Booking confirmation timestamp is missing.";

        // Admin is authoritative. The window is 12 hours after approval
        // for a one-day rental and 24 hours for longer rentals, but never
        // extends past the scheduled pickup time.
        if (requestedAt > DateTimeOffset.UtcNow ||
            !CancellationWindowRules.CanRequest(
                booking.ReviewedAtUtc.Value.ToUniversalTime(),
                booking.ScheduledPickupAtUtc.Value.ToUniversalTime(),
                booking.RentalDays,
                requestedAt))
            return "Cancellation window has ended (12h for one-day rentals; 24h for longer rentals, always before pickup).";
        if (await context.Rentals.AnyAsync(r => r.ReservationId == booking.Id, ct))
            return "Equipment has already been picked up.";
        return null;
    }

    public void Reject(Guid bookingId, Guid correlationId, string reason) =>
        events.QueueMessage(MessageTypes.RentalCancellationRejected, RoutingKeys.RentalCancellationRejected,
            new RentalCancellationRejected(bookingId, reason), correlationId);
}

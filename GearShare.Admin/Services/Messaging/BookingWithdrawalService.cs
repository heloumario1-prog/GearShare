using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services.Messaging;

/// <summary>
/// Resolves withdrawal of an accepted offer before Admin approval.
/// All changes and the resulting Outbox message are committed in the
/// Inbox processor's existing serializable transaction.
/// </summary>
public sealed class BookingWithdrawalService(
    ApplicationDbContext db,
    CatalogueEventService events)
{
    private const string WithdrawalReason =
        "Customer withdrew the request before Admin approval.";

    public async Task ProcessAsync(
        MessageEnvelope<RentalReservationWithdrawalRequested> envelope,
        CancellationToken ct = default)
    {
        var request = envelope.Payload;

        if (request.InquiryId == Guid.Empty ||
            request.OfferId == Guid.Empty ||
            envelope.CorrelationId != request.InquiryId)
        {
            throw new ArgumentException("Invalid reservation withdrawal request.");
        }

        var offer = await db.RentalOffers.SingleOrDefaultAsync(
            x => x.Id == request.OfferId &&
                 x.InquiryId == request.InquiryId,
            ct);

        if (offer is null)
        {
            Resolve(request, false,
                "The offer was not found. Contact Admin.",
                envelope.CorrelationId);
            return;
        }

        if (offer.WithdrawnAtUtc.HasValue)
        {
            Resolve(request, true, WithdrawalReason, envelope.CorrelationId);
            return;
        }

        var reservation = await db.Reservations
            .SingleOrDefaultAsync(x => x.AcceptedOfferId == request.OfferId, ct);

        if (reservation is null)
        {
            // The offer acceptance may arrive after the withdrawal.
            // This marker stops that late acceptance from making a reservation.
            offer.WithdrawnAtUtc = envelope.OccurredAtUtc;
            Resolve(request, true, WithdrawalReason, envelope.CorrelationId);
            return;
        }

        if (reservation.Status == ReservationStatus.Requested &&
            reservation.BookingStatus is null)
        {
            reservation.Status = ReservationStatus.Cancelled;
            reservation.CancelledAtUtc = DateTimeOffset.UtcNow;
            reservation.DecisionReason = WithdrawalReason;
            offer.WithdrawnAtUtc = envelope.OccurredAtUtc;

            Resolve(request, true, WithdrawalReason, envelope.CorrelationId);
            return;
        }

        // If Admin approved the booking first, do not silently cancel an
        // authoritative booking. Client can submit a normal cancellation
        // request using the 12h/24h policy after confirmation arrives.
        Resolve(request, false,
            "Admin has already reviewed this reservation. Check your booking status and request cancellation if eligible.",
            envelope.CorrelationId);
    }

    private void Resolve(
        RentalReservationWithdrawalRequested request,
        bool withdrawn,
        string reason,
        Guid correlationId)
    {
        events.QueueMessage(
            MessageTypes.RentalReservationWithdrawalResolved,
            RoutingKeys.RentalReservationWithdrawalResolved,
            new RentalReservationWithdrawalResolved(
                request.InquiryId, request.OfferId, withdrawn, reason),
            correlationId);
    }
}

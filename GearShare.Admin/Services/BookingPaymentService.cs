using GearShare.Admin.Data;
using GearShare.Admin.Models;
using GearShare.Admin.Services.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services;

public sealed class BookingPaymentService(
    ApplicationDbContext context,
    CatalogueEventService eventService)
{
    public async Task ProcessAsync(
        MessageEnvelope<PaymentResultRecorded> envelope,
        CancellationToken cancellationToken = default)
    {
        var payment = envelope.Payload;

        if (payment.BookingId == Guid.Empty ||
            payment.PaymentAttemptId == Guid.Empty ||
            payment.Amount <= 0 ||
            payment.Currency != ContractRules.Currency ||
            !Enum.IsDefined(payment.Outcome))
        {
            throw new ArgumentException(
                "Invalid payment result.");
        }

        var reservation = await context.Reservations
            .FirstOrDefaultAsync(
                r => r.Id == payment.BookingId,
                cancellationToken);

        if (reservation == null)
        {
            throw new ArgumentException(
                "Booking was not found.");
        }

        if (reservation.ApprovedTotal != payment.Amount ||
            reservation.Currency != payment.Currency)
        {
            throw new ArgumentException(
                "Payment amount or currency does not match.");
        }

        if (!reservation.PaymentDueAtUtc.HasValue)
        {
            throw new InvalidOperationException(
                "Booking payment deadline is missing.");
        }

        var duplicateAttempt = await context.BookingPaymentRecords.AnyAsync(
            x => x.BookingId == payment.BookingId && x.PaymentAttemptId == payment.PaymentAttemptId,
            cancellationToken);
        if (duplicateAttempt) return;

        var now = DateTimeOffset.UtcNow;
        var eligible = reservation.BookingStatus == BookingStatus.AwaitingPayment &&
                       reservation.Status == ReservationStatus.Approved;
        var late = !eligible || now >= reservation.PaymentDueAtUtc.Value;
        var reconciliation = late && payment.Outcome == PaymentOutcome.Succeeded;
        context.BookingPaymentRecords.Add(new BookingPaymentRecord
        {
            Id = Guid.NewGuid(), BookingId = payment.BookingId,
            PaymentAttemptId = payment.PaymentAttemptId, MessageId = envelope.MessageId,
            Amount = payment.Amount, Currency = payment.Currency, Outcome = payment.Outcome,
            RecordedAtUtc = now, RequiresReconciliation = reconciliation,
            ReconciliationReason = reconciliation ? "Successful payment received after booking closed or payment deadline." : null
        });

        if (!eligible)
            return;

        if (now >= reservation.PaymentDueAtUtc.Value)
        {
            Expire(reservation, envelope.CorrelationId);
            return;
        }

        if (payment.Outcome == PaymentOutcome.Failed)
        {
            CloseBooking(reservation, BookingStatus.Cancelled, "Payment failed.", envelope.CorrelationId);
            return;
        }

        var priorSuccess = await context.BookingPaymentRecords.AnyAsync(
            x => x.BookingId == payment.BookingId && x.Outcome == PaymentOutcome.Succeeded &&
                 x.PaymentAttemptId != payment.PaymentAttemptId, cancellationToken);
        if (priorSuccess)
        {
            var attempt = await context.BookingPaymentRecords.SingleAsync(
                x => x.BookingId == payment.BookingId && x.PaymentAttemptId == payment.PaymentAttemptId,
                cancellationToken);
            attempt.RequiresReconciliation = true;
            attempt.ReconciliationReason = "Additional successful payment attempt requires manual reconciliation.";
            return;
        }

        reservation.BookingStatus = BookingStatus.Paid;
        reservation.BookingRevision++;

        var statusChanged = new BookingStatusChanged(
            reservation.Id,
            BookingStatus.Paid,
            reservation.BookingRevision);

        eventService.QueueMessage(
            MessageTypes.BookingStatusChanged,
            RoutingKeys.BookingStatusChanged,
            statusChanged,
            envelope.CorrelationId);
    }

    public void Expire(
        Reservation reservation,
        Guid correlationId)
    {
        if (reservation.BookingStatus !=
                BookingStatus.AwaitingPayment ||
            reservation.Status !=
                ReservationStatus.Approved)
        {
            return;
        }

        CloseBooking(reservation, BookingStatus.Expired, "Payment deadline expired.", correlationId);
    }

    private void CloseBooking(Reservation reservation, BookingStatus status, string reason, Guid correlationId)
    {
        reservation.BookingStatus = status;
        reservation.BookingRevision++;
        reservation.Status = ReservationStatus.Cancelled;
        reservation.CancelledAtUtc = DateTimeOffset.UtcNow;
        reservation.DecisionReason = reason;
        if (reservation.CancellationRequestedAtUtc.HasValue && !reservation.CancellationDecidedAtUtc.HasValue)
        {
            reservation.CancellationDecidedAtUtc = DateTimeOffset.UtcNow;
            reservation.CancellationDecisionReason = reason;
            reservation.CancellationReviewedByUserId = null;
            if (reservation.CancellationCorrelationId.HasValue)
            {
                eventService.QueueMessage(MessageTypes.RentalCancellationRejected,
                    RoutingKeys.RentalCancellationRejected,
                    new RentalCancellationRejected(reservation.Id, reason),
                    reservation.CancellationCorrelationId.Value);
            }
        }
        eventService.QueueMessage(MessageTypes.BookingStatusChanged, RoutingKeys.BookingStatusChanged,
            new BookingStatusChanged(reservation.Id, status, reservation.BookingRevision, reason), correlationId);
    }
}

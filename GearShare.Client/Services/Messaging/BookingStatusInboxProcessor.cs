
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Services.Messaging;

public sealed class BookingStatusInboxProcessor(
    ApplicationDbContext db,
    ILogger<BookingStatusInboxProcessor> logger)
{
    public async Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken ct)
    {
        if (routingKey != RoutingKeys.BookingStatusChanged)
        {
            throw new NotSupportedException(
                $"Unsupported booking status event: {routingKey}");
        }

        var envelope =
            MessagingJson.DeserializeEnvelope<BookingStatusChanged>(
                body.Span);

        ValidateEnvelope(envelope);

        await using var transaction =
            await db.Database.BeginTransactionAsync(ct);

        if (await db.InboxMessages.AnyAsync(
            x => x.MessageId == envelope.MessageId, ct))
        {
            logger.LogInformation(
                "Duplicate booking status event ignored: {MessageId}",
                envelope.MessageId);
            return;
        }

        var booking = await db.RentalBookings
            .Include(x => x.Inquiry)
            .FirstOrDefaultAsync(
                x => x.BookingId == envelope.Payload.BookingId,
                ct);

        if (booking is null)
        {
            // Store the event for replay after confirmation.
            db.DeferredBookingStatusChanges.Add(
                new DeferredBookingStatusChange
                {
                    MessageId = envelope.MessageId,
                    BookingId = envelope.Payload.BookingId,
                    Revision = envelope.Payload.Revision,
                    EnvelopeJson = JsonSerializer.Serialize(
                        envelope,
                        MessagingJson.CreateOptions()),
                    ReceivedAtUtc = DateTime.UtcNow
                });

            logger.LogWarning(
                "Status revision {Revision} deferred: " +
                "booking {BookingId} has not arrived yet.",
                envelope.Payload.Revision,
                envelope.Payload.BookingId);
        }
        else
        {
            ApplyStatus(booking, envelope);
        }

        db.InboxMessages.Add(new InboxMessage
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            MessageType = envelope.MessageType,
            ProcessedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // Called from RentalBookingInboxProcessor while the
    // booking confirmation SQL transaction is still open.
    public async Task ReplayDeferredAsync(
        RentalBooking booking,
        CancellationToken ct)
    {
        var pending = await db.DeferredBookingStatusChanges
            .Where(x => x.BookingId == booking.BookingId)
            .OrderBy(x => x.Revision)
            .ThenBy(x => x.ReceivedAtUtc)
            .ToListAsync(ct);

        foreach (var item in pending)
        {
            var envelope =
                MessagingJson.DeserializeEnvelope<BookingStatusChanged>(
                    item.EnvelopeJson);

            ValidateEnvelope(envelope);

            if (envelope.MessageId != item.MessageId ||
                envelope.Payload.BookingId != item.BookingId ||
                envelope.Payload.Revision != item.Revision)
            {
                throw new JsonException(
                    "Deferred booking status metadata mismatch.");
            }

            ApplyStatus(booking, envelope);

            db.DeferredBookingStatusChanges.Remove(item);
        }
    }

    private static void ValidateEnvelope(
        MessageEnvelope<BookingStatusChanged> envelope)
    {
        var value = envelope.Payload;

        if (envelope.MessageId == Guid.Empty ||
            envelope.CorrelationId == Guid.Empty ||
            envelope.SchemaVersion != ContractRules.SchemaVersion ||
            envelope.MessageType != MessageTypes.BookingStatusChanged ||
            envelope.OccurredAtUtc.Offset != TimeSpan.Zero ||
            value.BookingId == Guid.Empty ||
            value.Revision < 1 ||
            !Enum.IsDefined(value.Status) ||
            (value.Reason is not null && value.Reason.Length > 1000))
        {
            throw new JsonException(
                "Invalid BookingStatusChanged event.");
        }
    }

    private void ApplyStatus(
        RentalBooking booking,
        MessageEnvelope<BookingStatusChanged> envelope)
    {
        var value = envelope.Payload;

        if (envelope.CorrelationId != booking.InquiryId &&
            envelope.CorrelationId != booking.BookingId)
        {
            throw new JsonException(
                "Booking status correlation does not match.");
        }

        if (envelope.OccurredAtUtc.UtcDateTime < booking.ConfirmedAtUtc)
        {
            throw new JsonException(
                "Booking status predates its confirmation.");
        }

        if (value.Revision <= booking.Revision)
        {
            logger.LogInformation(
                "Stale booking revision {Revision} ignored for {BookingId}.",
                value.Revision,
                booking.BookingId);

            return;
        }

        // Enforce legal state changes; never reopen a closed booking.
        bool allowed = booking.Status switch
        {
            BookingStatus.AwaitingPayment =>
                value.Status is BookingStatus.Paid
                    or BookingStatus.Cancelled
                    or BookingStatus.Expired,

            // A later approved cancellation can close a paid booking.
            BookingStatus.Paid =>
                value.Status is BookingStatus.Paid
                    or BookingStatus.Cancelled,

            BookingStatus.Cancelled =>
                value.Status == BookingStatus.Cancelled,

            BookingStatus.Expired =>
                value.Status == BookingStatus.Expired,

            _ => false
        };

        if (!allowed)
        {
            throw new JsonException(
                $"Invalid booking transition " +
                $"{booking.Status} -> {value.Status}.");
        }

        booking.Status = value.Status;
        booking.Revision = value.Revision;
        booking.StatusReason = value.Reason?.Trim();
        booking.StatusChangedAtUtc = envelope.OccurredAtUtc.UtcDateTime;

        booking.Inquiry.Status = value.Status switch
        {
            BookingStatus.Paid => "BookingPaid",
            BookingStatus.Cancelled => "BookingCancelled",
            BookingStatus.Expired => "BookingExpired",
            _ => "BookingConfirmed"
        };

        logger.LogInformation(
            "Booking {BookingId} now {Status}, revision {Revision}.",
            booking.BookingId,
            booking.Status,
            booking.Revision);
    }
}


using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Services.Messaging;

public sealed class BookingStatusInboxProcessor(
    ApplicationDbContext db,
    RentalStatusInboxProcessor rentalStatusProcessor,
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

        // Lock before checking either Inbox or booking existence: otherwise
        // a concurrent confirmation could miss an uncommitted deferral.
        await BookingInboxLock.AcquireAsync(
            db, envelope.Payload.BookingId, ct);

        if (await db.InboxMessages.AnyAsync(
            x => x.MessageId == envelope.MessageId, ct))
        {
            logger.LogInformation(
                "Duplicate booking status event: {MessageId}",
                envelope.MessageId);

            return;
        }

        var booking = await db.RentalBookings
            .Include(x => x.Inquiry)
            .SingleOrDefaultAsync(
                x => x.BookingId == envelope.Payload.BookingId,
                ct);

        if (booking is null)
        {
            await DeferStatusAsync(envelope, ct);
        }
        else
        {
            ApplyStatus(booking, envelope);

            // Payment approval or a terminal decision may unlock
            // deferred rental events or establish they are invalid.
            if (booking.Status != BookingStatus.AwaitingPayment)
            {
                await rentalStatusProcessor.ReplayDeferredAsync(
                    booking,
                    ct);
            }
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

    private async Task DeferStatusAsync(
        MessageEnvelope<BookingStatusChanged> envelope,
        CancellationToken ct)
    {
        var value = envelope.Payload;

        var existing = await db.DeferredBookingStatusChanges
            .SingleOrDefaultAsync(
                x => x.BookingId == value.BookingId &&
                     x.Revision == value.Revision &&
                     x.QuarantinedAtUtc == null,
                ct);

        if (existing is not null)
        {
            var previous =
                MessagingJson.DeserializeEnvelope<BookingStatusChanged>(
                    existing.EnvelopeJson);

            ValidateEnvelope(previous);

            if (previous.Payload.BookingId != value.BookingId ||
                previous.Payload.Revision != value.Revision ||
                previous.Payload.Status != value.Status ||
                !string.Equals(
                    BookingLifecycleRules.Normalize(
                        previous.Payload.Reason),
                    BookingLifecycleRules.Normalize(
                        value.Reason),
                    StringComparison.Ordinal))
            {
                throw new JsonException(
                    "Conflicting deferred booking status revision.");
            }

            logger.LogInformation(
                "Equivalent deferred status already exists for " +
                "booking {BookingId}, revision {Revision}.",
                value.BookingId,
                value.Revision);

            return;
        }

        db.DeferredBookingStatusChanges.Add(
            new DeferredBookingStatusChange
            {
                MessageId = envelope.MessageId,
                BookingId = value.BookingId,
                Revision = value.Revision,
                EnvelopeJson = JsonSerializer.Serialize(
                    envelope,
                    MessagingJson.CreateOptions()),
                ReceivedAtUtc = DateTime.UtcNow
            });

        logger.LogWarning(
            "Deferred booking status {BookingId}, revision {Revision}.",
            value.BookingId,
            value.Revision);
    }

    // Called inside the booking-confirmation transaction.
    public async Task ReplayDeferredAsync(
        RentalBooking booking,
        CancellationToken ct)
    {
        var pending = await db.DeferredBookingStatusChanges
            .Where(x =>
                x.BookingId == booking.BookingId &&
                x.QuarantinedAtUtc == null)
            .OrderBy(x => x.Revision)
            .ThenBy(x => x.ReceivedAtUtc)
            .ThenBy(x => x.MessageId)
            .ToListAsync(ct);

        foreach (var item in pending)
        {
            try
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
                        "Deferred booking metadata mismatch.");
                }

                ApplyStatus(booking, envelope);

                // Successfully applied or safely ignored as stale.
                db.DeferredBookingStatusChanges.Remove(item);
            }
            catch (JsonException ex)
            {
                // Do not roll back a valid booking confirmation
                // because one previously accepted deferred event
                // has incompatible business data.
                item.QuarantinedAtUtc = DateTime.UtcNow;

                item.QuarantineReason = ex.Message.Length > 1000
                    ? ex.Message[..1000]
                    : ex.Message;

                logger.LogError(
                    ex,
                    "Quarantined deferred status {MessageId} " +
                    "for booking {BookingId}.",
                    item.MessageId,
                    item.BookingId);
            }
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
                "Invalid BookingStatusChanged envelope.");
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
                "Booking status correlation mismatch.");
        }

        if (envelope.OccurredAtUtc.UtcDateTime <
            booking.ConfirmedAtUtc)
        {
            throw new JsonException(
                "Booking status event predates confirmation.");
        }

        bool shouldApply = BookingLifecycleRules.ShouldApply(
            booking.Status,
            booking.Revision,
            value.Status,
            value.Revision,
            booking.StatusReason,
            value.Reason,
            booking.StatusChangedAtUtc.HasValue);

        if (!shouldApply)
        {
            logger.LogInformation(
                "Duplicate or stale booking revision {Revision} " +
                "ignored for {BookingId}.",
                value.Revision,
                booking.BookingId);

            return;
        }

        booking.Status = value.Status;
        booking.Revision = value.Revision;
        booking.StatusReason =
            BookingLifecycleRules.Normalize(value.Reason);

        booking.StatusChangedAtUtc =
            envelope.OccurredAtUtc.UtcDateTime;

        booking.Inquiry.Status = value.Status switch
        {
            BookingStatus.Paid => "BookingPaid",
            BookingStatus.Cancelled => "BookingCancelled",
            BookingStatus.Expired => "BookingExpired",
            _ => "BookingConfirmed"
        };

        logger.LogInformation(
            "Booking {BookingId} moved to {Status}, " +
            "revision {Revision}.",
            booking.BookingId,
            booking.Status,
            booking.Revision);
    }
}

using System.Data;
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Services.Messaging;

public sealed class RentalStatusInboxProcessor(
    ApplicationDbContext db,
    ILogger<RentalStatusInboxProcessor> logger)
{
    public async Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken ct)
    {
        if (routingKey != RoutingKeys.RentalStatusChanged)
        {
            throw new NotSupportedException(
                $"Unsupported rental event: {routingKey}");
        }

        var envelope =
            MessagingJson.DeserializeEnvelope<RentalStatusChanged>(
                body.Span);

        ValidateEnvelope(envelope);

        await using var transaction =
            await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, ct);

        // Coordinate pickup/return arrivals with booking confirmation,
        // payment transitions and deferred rental-status replay.
        await BookingInboxLock.AcquireAsync(
            db, envelope.Payload.BookingId, ct);

        if (await db.InboxMessages.AnyAsync(
            x => x.MessageId == envelope.MessageId, ct))
        {
            logger.LogInformation(
                "Duplicate rental event {MessageId} ignored.",
                envelope.MessageId);

            return;
        }

        var booking = await db.RentalBookings
            .SingleOrDefaultAsync(
                x => x.BookingId == envelope.Payload.BookingId,
                ct);

        if (booking is null)
        {
            await DeferAsync(envelope, ct);
        }
        else
        {
            ValidateAgainstBooking(booking, envelope);

            var fulfillment =
                await FindFulfillmentAsync(booking.BookingId, ct);

            if (booking.Status == BookingStatus.AwaitingPayment)
            {
                // Wait for Admin's authoritative Paid decision.
                await DeferAsync(envelope, ct);
            }
            else if (!CanTrackRental(booking, fulfillment))
            {
                throw new JsonException(
                    "Booking is not eligible for rental tracking.");
            }
            else if (envelope.Payload.Revision >
                     (fulfillment?.Revision ?? 0) + 1)
            {
                // A previous rental revision has not arrived yet.
                await DeferAsync(envelope, ct);
            }
            else
            {
                ApplyStatus(booking, fulfillment, envelope);

                // A newly applied revision may unlock later ones.
                await ReplayDeferredAsync(booking, ct);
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

    // Called by booking processors inside their SQL transaction.
    public async Task ReplayDeferredAsync(
        RentalBooking booking,
        CancellationToken ct)
    {
        if (booking.Status == BookingStatus.AwaitingPayment)
            return;

        var pending = await db.DeferredRentalStatusChanges
            .Where(x =>
                x.BookingId == booking.BookingId &&
                x.QuarantinedAtUtc == null)
            .OrderBy(x => x.Revision)
            .ThenBy(x => x.ReceivedAtUtc)
            .ToListAsync(ct);

        if (pending.Count == 0)
            return;

        var fulfillment =
            await FindFulfillmentAsync(booking.BookingId, ct);

        if (!CanTrackRental(booking, fulfillment))
        {
            // A closed booking with no active rental cannot start
            // a rental later. Retain the events for investigation.
            foreach (var item in pending)
            {
                Quarantine(
                    item,
                    "Booking closed before rental tracking could begin.");
            }

            return;
        }

        foreach (var item in pending)
        {
            fulfillment =
                await FindFulfillmentAsync(booking.BookingId, ct);

            long currentRevision = fulfillment?.Revision ?? 0;

            if (item.Revision > currentRevision + 1)
            {
                // Still waiting for an earlier revision.
                break;
            }

            try
            {
                var envelope =
                    MessagingJson.DeserializeEnvelope<RentalStatusChanged>(
                        item.EnvelopeJson);

                ValidateEnvelope(envelope);

                if (envelope.MessageId != item.MessageId ||
                    envelope.Payload.BookingId != item.BookingId ||
                    envelope.Payload.Revision != item.Revision)
                {
                    throw new JsonException(
                        "Deferred rental metadata mismatch.");
                }

                ValidateAgainstBooking(booking, envelope);

                ApplyStatus(booking, fulfillment, envelope);

                // Successfully applied or ignored as stale.
                db.DeferredRentalStatusChanges.Remove(item);

                logger.LogInformation(
                    "Replayed rental event {MessageId}.",
                    item.MessageId);
            }
            catch (JsonException ex)
            {
                Quarantine(item, ex.Message);

                logger.LogWarning(
                    ex,
                    "Quarantined deferred rental event {MessageId}.",
                    item.MessageId);
            }
        }
    }

    private async Task DeferAsync(
        MessageEnvelope<RentalStatusChanged> envelope,
        CancellationToken ct)
    {
        var value = envelope.Payload;

        var existing = await db.DeferredRentalStatusChanges
            .SingleOrDefaultAsync(
                x => x.BookingId == value.BookingId &&
                     x.Revision == value.Revision &&
                     x.QuarantinedAtUtc == null,
                ct);

        if (existing is not null)
        {
            var previous =
                MessagingJson.DeserializeEnvelope<RentalStatusChanged>(
                    existing.EnvelopeJson);

            ValidateEnvelope(previous);

            if (previous.Payload.Status != value.Status ||
                previous.Payload.BookingId != value.BookingId ||
                previous.Payload.ChangedAtUtc != value.ChangedAtUtc ||
                previous.CorrelationId != envelope.CorrelationId)
            {
                throw new JsonException(
                    "Conflicting deferred rental status revision.");
            }

            logger.LogInformation(
                "Equivalent deferred rental event already exists: " +
                "{BookingId}, revision {Revision}.",
                value.BookingId,
                value.Revision);

            return;
        }

        db.DeferredRentalStatusChanges.Add(
            new DeferredRentalStatusChange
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
            "Deferred rental status {BookingId}, revision {Revision}.",
            value.BookingId,
            value.Revision);
    }

    private RentalFulfillment? GetTrackedFulfillment(Guid bookingId)
    {
        return db.RentalFulfillments.Local
            .FirstOrDefault(x => x.BookingId == bookingId);
    }

    private async Task<RentalFulfillment?> FindFulfillmentAsync(
        Guid bookingId,
        CancellationToken ct)
    {
        // Also find a newly created, not-yet-saved row during
        // deferred replay inside another processor's transaction.
        var tracked = GetTrackedFulfillment(bookingId);

        return tracked ?? await db.RentalFulfillments
            .SingleOrDefaultAsync(
                x => x.BookingId == bookingId,
                ct);
    }

    private static bool CanTrackRental(
        RentalBooking booking,
        RentalFulfillment? fulfillment)
    {
        return booking.Status == BookingStatus.Paid ||
               (booking.Status == BookingStatus.Cancelled &&
                fulfillment is not null);
    }

    private void ApplyStatus(
        RentalBooking booking,
        RentalFulfillment? fulfillment,
        MessageEnvelope<RentalStatusChanged> envelope)
    {
        var value = envelope.Payload;

        bool shouldApply = RentalLifecycleRules.ShouldApply(
            fulfillment?.Status ?? RentalStatus.NotPickedUp,
            fulfillment?.Revision ?? 0,
            fulfillment?.ChangedAtUtc,
            value.Status,
            value.Revision,
            value.ChangedAtUtc.UtcDateTime);

        if (!shouldApply)
        {
            logger.LogInformation(
                "Stale/equivalent rental revision {Revision} ignored.",
                value.Revision);

            return;
        }

        if (fulfillment is null)
        {
            fulfillment = new RentalFulfillment
            {
                BookingId = booking.BookingId
            };

            db.RentalFulfillments.Add(fulfillment);
        }

        fulfillment.Status = value.Status;
        fulfillment.Revision = value.Revision;
        fulfillment.ChangedAtUtc =
            value.ChangedAtUtc.UtcDateTime;

        db.RentalFulfillmentHistory.Add(
            new RentalFulfillmentHistoryEntry
            {
                MessageId = envelope.MessageId,
                BookingId = booking.BookingId,
                Fulfillment = fulfillment,
                Status = value.Status,
                Revision = value.Revision,
                ChangedAtUtc = value.ChangedAtUtc.UtcDateTime,
                RecordedAtUtc = DateTime.UtcNow
            });

        logger.LogInformation(
            "Rental {BookingId}: {Status}, revision {Revision}.",
            booking.BookingId,
            value.Status,
            value.Revision);
    }

    private static void ValidateEnvelope(
        MessageEnvelope<RentalStatusChanged> envelope)
    {
        var value = envelope.Payload;

        if (envelope.MessageId == Guid.Empty ||
            envelope.CorrelationId == Guid.Empty ||
            envelope.SchemaVersion != ContractRules.SchemaVersion ||
            envelope.MessageType != MessageTypes.RentalStatusChanged ||
            envelope.OccurredAtUtc.Offset != TimeSpan.Zero ||
            value.BookingId == Guid.Empty ||
            value.Revision < 1 ||
            value.ChangedAtUtc.Offset != TimeSpan.Zero ||
            !Enum.IsDefined(value.Status) ||
            value.ChangedAtUtc >
                envelope.OccurredAtUtc.AddMinutes(5))
        {
            throw new JsonException(
                "Invalid RentalStatusChanged event.");
        }
    }

    private static void ValidateAgainstBooking(
        RentalBooking booking,
        MessageEnvelope<RentalStatusChanged> envelope)
    {
        var value = envelope.Payload;

        if (envelope.CorrelationId != booking.InquiryId &&
            envelope.CorrelationId != booking.BookingId)
        {
            throw new JsonException(
                "Rental event correlation mismatch.");
        }

        if (value.ChangedAtUtc.UtcDateTime <
            booking.ConfirmedAtUtc)
        {
            throw new JsonException(
                "Rental event predates booking confirmation.");
        }

        // Rental activity must not precede Admin's payment approval.
        if (booking.Status == BookingStatus.Paid &&
            booking.StatusChangedAtUtc is DateTime paidAt &&
            value.ChangedAtUtc.UtcDateTime < paidAt)
        {
            throw new JsonException(
                "Rental event predates payment confirmation.");
        }
    }

    private static void Quarantine(
        DeferredRentalStatusChange item,
        string reason)
    {
        item.QuarantinedAtUtc = DateTime.UtcNow;
        item.QuarantineReason = reason.Length > 1000
            ? reason[..1000]
            : reason;
    }
}
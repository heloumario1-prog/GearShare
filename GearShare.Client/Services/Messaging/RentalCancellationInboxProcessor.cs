
using System.Text.Json;
using GearShare.Client.Data;
using GearShare.Client.Models.Messaging;
using GearShare.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Services.Messaging;

public sealed class RentalCancellationInboxProcessor(
    ApplicationDbContext db,
    ILogger<RentalCancellationInboxProcessor> logger)
{
    public async Task ProcessAsync(
        string routingKey,
        ReadOnlyMemory<byte> body,
        CancellationToken ct)
    {
        if (routingKey != RoutingKeys.RentalCancellationRejected)
        {
            throw new NotSupportedException(
                $"Unsupported cancellation event: {routingKey}");
        }

        var envelope =
            MessagingJson.DeserializeEnvelope<RentalCancellationRejected>(
                body.Span);

        var payload = envelope.Payload;

        if (envelope.MessageId == Guid.Empty ||
            envelope.CorrelationId == Guid.Empty ||
            envelope.SchemaVersion != ContractRules.SchemaVersion ||
            envelope.MessageType != MessageTypes.RentalCancellationRejected ||
            envelope.OccurredAtUtc.Offset != TimeSpan.Zero ||
            payload.BookingId == Guid.Empty ||
            string.IsNullOrWhiteSpace(payload.Reason) ||
            payload.Reason.Length > 1000)
        {
            throw new JsonException(
                "Invalid cancellation rejection event.");
        }

        await using var transaction =
            await db.Database.BeginTransactionAsync(ct);

        if (await db.InboxMessages.AnyAsync(
            x => x.MessageId == envelope.MessageId, ct))
        {
            logger.LogInformation(
                "Duplicate cancellation rejection {MessageId}.",
                envelope.MessageId);

            return;
        }

        var booking = await db.RentalBookings
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.BookingId == payload.BookingId,
                ct);

        var request = await db.RentalCancellationRequests
            .SingleOrDefaultAsync(
                x => x.BookingId == payload.BookingId,
                ct);

        if (booking is null || request is null)
        {
            throw new JsonException(
                "Cancellation rejection has no matching request.");
        }

        if (envelope.CorrelationId != booking.InquiryId &&
            envelope.CorrelationId != booking.BookingId)
        {
            throw new JsonException(
                "Cancellation rejection correlation mismatch.");
        }

        if (booking.Status is BookingStatus.Cancelled
            or BookingStatus.Expired)
        {
            // An old rejection must not undo a final Admin decision.
            logger.LogWarning(
                "Ignoring late cancellation rejection for {BookingId}.",
                booking.BookingId);
        }
        else
        {
            string normalizedReason = payload.Reason.Trim();

            if (request.RejectedAtUtc.HasValue)
            {
                if (request.RejectionReason != normalizedReason)
                {
                    throw new JsonException(
                        "Conflicting cancellation rejection reasons.");
                }

                logger.LogInformation(
                    "Equivalent rejection ignored for {BookingId}.",
                    booking.BookingId);
            }
            else
            {
                request.RejectedAtUtc =
                    envelope.OccurredAtUtc.UtcDateTime;

                request.RejectionReason = normalizedReason;

                logger.LogInformation(
                    "Admin rejected cancellation for {BookingId}: {Reason}",
                    booking.BookingId,
                    normalizedReason);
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
}

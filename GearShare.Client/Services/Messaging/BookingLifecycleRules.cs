
using System.Text.Json;
using GearShare.Contracts;

namespace GearShare.Client.Services.Messaging;

public static class BookingLifecycleRules
{
    // Returns true if the incoming status should be applied.
    // Returns false for stale or identical status messages.
    // Throws JsonException for conflicting or illegal events.
    public static bool ShouldApply(
        BookingStatus currentStatus,
        long currentRevision,
        BookingStatus incomingStatus,
        long incomingRevision,
        string? currentReason = null,
        string? incomingReason = null,
        bool hasRecordedStatusChange = false)
    {
        if (currentRevision < 1 ||
            incomingRevision < 1 ||
            !Enum.IsDefined(currentStatus) ||
            !Enum.IsDefined(incomingStatus))
        {
            throw new JsonException(
                "Invalid booking status or revision.");
        }

        if (incomingRevision < currentRevision)
        {
            // A truly stale event cannot overwrite newer state.
            return false;
        }

        if (incomingRevision == currentRevision)
        {
            // Same revision with different status is a conflict,
            // not a harmless duplicate.
            if (incomingStatus != currentStatus)
            {
                throw new JsonException(
                    "Conflicting statuses share the same revision.");
            }

            if (hasRecordedStatusChange &&
                !string.Equals(
                    Normalize(currentReason),
                    Normalize(incomingReason),
                    StringComparison.Ordinal))
            {
                throw new JsonException(
                    "Conflicting reasons share the same revision.");
            }

            return false;
        }

        bool allowed = currentStatus switch
        {
            BookingStatus.AwaitingPayment =>
                incomingStatus is BookingStatus.Paid
                    or BookingStatus.Cancelled
                    or BookingStatus.Expired,

            BookingStatus.Paid =>
                incomingStatus is BookingStatus.Paid
                    or BookingStatus.Cancelled,

            BookingStatus.Cancelled =>
                incomingStatus == BookingStatus.Cancelled,

            BookingStatus.Expired =>
                incomingStatus == BookingStatus.Expired,

            _ => false
        };

        if (!allowed)
        {
            throw new JsonException(
                $"Illegal booking transition: " +
                $"{currentStatus} -> {incomingStatus}.");
        }

        return true;
    }

    public static string? Normalize(string? reason)
    {
        return string.IsNullOrWhiteSpace(reason)
            ? null
            : reason.Trim();
    }
}

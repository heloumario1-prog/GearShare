
using System.Text.Json;
using GearShare.Contracts;

namespace GearShare.Client.Services.Messaging;

public static class RentalLifecycleRules
{
    public static bool ShouldApply(
        RentalStatus currentStatus,
        long currentRevision,
        DateTime? currentChangedAtUtc,
        RentalStatus incomingStatus,
        long incomingRevision,
        DateTime incomingChangedAtUtc)
    {
        if (!Enum.IsDefined(currentStatus) ||
            !Enum.IsDefined(incomingStatus) ||
            currentRevision < 0 ||
            incomingRevision < 1)
        {
            throw new JsonException(
                "Invalid rental status or revision.");
        }

        if (incomingRevision < currentRevision)
        {
            return false;
        }

        if (incomingRevision == currentRevision)
        {
            if (currentStatus != incomingStatus ||
                currentChangedAtUtc != incomingChangedAtUtc)
            {
                throw new JsonException(
                    "Conflicting rental events share a revision.");
            }

            return false;
        }

        if (currentChangedAtUtc.HasValue &&
            incomingChangedAtUtc < currentChangedAtUtc.Value)
        {
            throw new JsonException(
                "Rental status timestamp moved backwards.");
        }

        bool allowed = currentStatus switch
        {
            RentalStatus.NotPickedUp =>
                incomingStatus is RentalStatus.NotPickedUp
                    or RentalStatus.PickedUp,

            RentalStatus.PickedUp =>
                incomingStatus is RentalStatus.PartiallyReturned
                    or RentalStatus.Returned,

            // Multiple partial-return events are possible.
            RentalStatus.PartiallyReturned =>
                incomingStatus is RentalStatus.PartiallyReturned
                    or RentalStatus.Returned,

            // A completed return cannot be reopened.
            RentalStatus.Returned => false,

            _ => false
        };

        if (!allowed)
        {
            throw new JsonException(
                $"Invalid rental transition: " +
                $"{currentStatus} -> {incomingStatus}.");
        }

        return true;
    }
}

namespace GearShare.Contracts;

/// <summary>
/// Customer cancellation is permitted until the earlier of:
/// - 12h after confirmation for a 1-day rental;
/// - 24h after confirmation for a multi-day rental;
/// - the scheduled equipment pickup.
/// The boundary itself is exclusive.
/// </summary>
public static class CancellationWindowRules
{
    public static TimeSpan WindowForDays(int rentalDays) => rentalDays switch
    {
        1 => TimeSpan.FromHours(12),
        >= 2 => TimeSpan.FromHours(24),
        _ => throw new ArgumentOutOfRangeException(nameof(rentalDays))
    };

    public static DateTimeOffset DeadlineUtc(
        DateTimeOffset confirmedAtUtc,
        DateTimeOffset scheduledPickupAtUtc,
        int rentalDays)
    {
        if (confirmedAtUtc.Offset != TimeSpan.Zero ||
            scheduledPickupAtUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Dates must be UTC.");

        DateTimeOffset afterConfirmation =
            confirmedAtUtc.Add(WindowForDays(rentalDays));
        return afterConfirmation <= scheduledPickupAtUtc
            ? afterConfirmation : scheduledPickupAtUtc;
    }

    public static bool CanRequest(
        DateTimeOffset confirmedAtUtc,
        DateTimeOffset scheduledPickupAtUtc,
        int rentalDays,
        DateTimeOffset requestedAtUtc)
    {
        if (requestedAtUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Request time must be UTC.");

        return requestedAtUtc >= confirmedAtUtc &&
               requestedAtUtc < DeadlineUtc(
                   confirmedAtUtc, scheduledPickupAtUtc, rentalDays);
    }
}

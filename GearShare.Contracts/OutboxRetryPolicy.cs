namespace GearShare.Contracts;
public static class OutboxRetryPolicy
{
    public static int DelaySeconds(int failedAttempt)
    {
        if (failedAttempt < 1) throw new ArgumentOutOfRangeException(nameof(failedAttempt));
        return Math.Min(300, 5 * (1 << Math.Min(failedAttempt - 1, 6)));
    }
}

using System.Globalization;

namespace GearShare.Admin.Services;

/// <summary>
/// Displays UTC timestamps in Lebanon local time, including daylight-saving changes.
/// UTC timestamps loaded from SQL Server may have DateTimeKind.Unspecified.
/// </summary>
public static class LebanonTime
{
    private static readonly Lazy<TimeZoneInfo> Zone = new(() =>
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Middle East Standard Time");
        }
    });

    public static DateTime ToLebanon(DateTime utcValue)
    {
        var utc = DateTime.SpecifyKind(utcValue, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, Zone.Value);
    }

    public static DateTime ToLebanon(DateTimeOffset instant)
        => TimeZoneInfo.ConvertTime(instant, Zone.Value).DateTime;

    public static DateOnly Today()
        => DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Zone.Value).DateTime);

    public static string Format(DateTime utcValue)
        => ToLebanon(utcValue).ToString("dd MMM yyyy, h:mm tt", CultureInfo.InvariantCulture)
           + " (Lebanon time)";

    public static string Format(DateTimeOffset instant)
        => ToLebanon(instant).ToString("dd MMM yyyy, h:mm tt", CultureInfo.InvariantCulture)
           + " (Lebanon time)";
}

using System.Globalization;

namespace GearShare.Client.Services;

public static class RentalPickupTime
{
    private static readonly Lazy<TimeZoneInfo> LebanonZone =
        new(() =>
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(
                    "Asia/Beirut");
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.FindSystemTimeZoneById(
                    "Middle East Standard Time");
            }
        });

    public static DateTime ToLebanon(DateTime utcDateTime)
    {
        // EF Core can return UTC database values with
        // DateTimeKind.Unspecified. They are still UTC.
        var utc = DateTime.SpecifyKind(
            utcDateTime,
            DateTimeKind.Utc);

        return TimeZoneInfo.ConvertTimeFromUtc(
            utc,
            LebanonZone.Value);
    }

    public static DateTime ToLebanon(DateTimeOffset instant)
    {
        return TimeZoneInfo.ConvertTime(
            instant,
            LebanonZone.Value).DateTime;
    }

    public static string FormatLebanon(DateTime utcDateTime)
    {
        return ToLebanon(utcDateTime)
            .ToString(
                "dd MMM yyyy, h:mm tt",
                CultureInfo.InvariantCulture)
            + " (Lebanon time)";
    }

    public static string FormatLebanon(DateTimeOffset instant)
    {
        return ToLebanon(instant)
            .ToString(
                "dd MMM yyyy, h:mm tt",
                CultureInfo.InvariantCulture)
            + " (Lebanon time)";
    }
}
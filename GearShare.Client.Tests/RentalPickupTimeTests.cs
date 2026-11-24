using GearShare.Client.Services;

namespace GearShare.Client.Tests;

public sealed class RentalPickupTimeTests
{
    [Fact]
    public void Winter_UsesUtcPlusTwo()
    {
        var utc = new DateTime(
            2026, 12, 8, 8, 0, 0,
            DateTimeKind.Utc);

        var local = RentalPickupTime.ToLebanon(utc);

        Assert.Equal(10, local.Hour);
        Assert.Equal(8, local.Day);
    }

    [Fact]
    public void Summer_UsesUtcPlusThree()
    {
        var utc = new DateTime(
            2026, 7, 1, 8, 0, 0,
            DateTimeKind.Utc);

        var local = RentalPickupTime.ToLebanon(utc);

        Assert.Equal(11, local.Hour);
    }

    [Fact]
    public void MidnightCrossing_ChangesCalendarDate()
    {
        var utc = new DateTime(
            2026, 12, 8, 23, 30, 0,
            DateTimeKind.Utc);

        var local = RentalPickupTime.ToLebanon(utc);

        Assert.Equal(
            new DateTime(2026, 12, 9, 1, 30, 0),
            local);
    }

    [Fact]
    public void SqlServerUnspecifiedKind_IsTreatedAsUtc()
    {
        var utc = new DateTime(
            2026, 12, 8, 8, 0, 0,
            DateTimeKind.Unspecified);

        var local = RentalPickupTime.ToLebanon(utc);

        Assert.Equal(10, local.Hour);
    }

    [Fact]
    public void FormattedDate_IdentifiesLebanonTime()
    {
        var utc = new DateTime(
            2026, 12, 8, 8, 0, 0,
            DateTimeKind.Utc);

        string result = RentalPickupTime.FormatLebanon(utc);

        Assert.Contains("10:00 AM", result);
        Assert.Contains("Lebanon time", result);
    }
}
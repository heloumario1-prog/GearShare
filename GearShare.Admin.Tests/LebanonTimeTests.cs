using GearShare.Admin.Services;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class LebanonTimeTests
{
    [Theory]
    [InlineData(2026, 1, 15, "15 Jan 2026, 2:00 PM (Lebanon time)")]
    [InlineData(2026, 7, 15, "15 Jul 2026, 3:00 PM (Lebanon time)")]
    public void Utc_timestamps_display_Lebanon_winter_and_summer_offsets(
        int year, int month, int day, string expected)
    {
        var utc = new DateTime(year, month, day, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(expected, LebanonTime.Format(utc));
        Assert.Equal(expected, LebanonTime.Format(new DateTimeOffset(utc)));
    }

    [Fact]
    public void SqlServer_unspecified_kind_is_interpreted_as_UTC()
    {
        var databaseUtc = new DateTime(2026, 7, 15, 12, 0, 0, DateTimeKind.Unspecified);
        Assert.Equal("15 Jul 2026, 3:00 PM (Lebanon time)", LebanonTime.Format(databaseUtc));
    }
}

using System.IO.Compression;
using System.Net;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class ReportsHttpTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    [Theory]
    [InlineData("Admin")]
    [InlineData("Manager")]
    public async Task Admin_and_manager_can_open_reports(string role)
    {
        using var host = sql.Host(); using var client = host.Client(role);
        using var response = await client.GetAsync("/Reports?from=2026-01-01&to=2026-01-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Operations reports", html);
    }

    [Fact]
    public async Task Staff_cannot_open_reports_or_export()
    {
        using var host = sql.Host(); using var client = host.Client("Staff");
        using var page = await client.GetAsync("/Reports");
        using var export = await client.GetAsync("/Reports/Export?from=2026-01-01&to=2026-01-31");
        Assert.Equal(HttpStatusCode.Forbidden, page.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, export.StatusCode);
    }

    [Fact]
    public async Task Anonymous_is_challenged_for_reports()
    {
        using var host = sql.Host(); using var client = host.Client();
        using var response = await client.GetAsync("/Reports");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Empty_period_shows_empty_states_and_loads_local_chart_library()
    {
        using var host = sql.Host(); using var client = host.Client("Admin");
        var html = await client.GetStringAsync("/Reports?from=2000-01-01&to=2000-01-31");
        Assert.Contains("No data in this period.", html);
        Assert.Contains("/lib/chartjs/chart.umd.js", html);
        Assert.DoesNotContain("cdn.", html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/Reports?from=2026-02-01&to=2026-01-01")]
    [InlineData("/Reports?from=2024-01-01&to=2026-01-01")]
    [InlineData("/Reports/Export?from=2026-02-01&to=2026-01-01")]
    [InlineData("/Reports/Export")]
    public async Task Invalid_date_ranges_are_rejected(string url)
    {
        using var host = sql.Host(); using var client = host.Client("Admin");
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Health_endpoint_is_anonymous_and_reports_status_only()
    {
        using var host = sql.Host(); using var client = host.Client();
        using var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        // The test host has a database but no RabbitMQ connection: Degraded.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(body, new[] { "Healthy", "Degraded" });
        Assert.DoesNotContain("Server=", body);
    }

    [Fact]
    public async Task Export_returns_a_valid_xlsx_package()
    {
        using var host = sql.Host(); using var client = host.Client("Manager");
        using var response = await client.GetAsync("/Reports/Export?from=2026-01-01&to=2026-01-31");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);

        await using var stream = await response.Content.ReadAsStreamAsync();
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var names = zip.Entries.Select(e => e.FullName).ToHashSet();
        Assert.Contains("[Content_Types].xml", names);
        Assert.Contains("xl/workbook.xml", names);
        Assert.Contains("xl/worksheets/sheet1.xml", names);

        using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var sheet = await reader.ReadToEndAsync();
        Assert.Contains("Accepted USD payments", sheet);
    }
}

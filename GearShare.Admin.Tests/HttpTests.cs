using System.Net;
using System.Text.RegularExpressions;
using GearShare.Admin.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GearShare.Admin.Tests;

public sealed class HttpTests(SqlFixture sql) : IClassFixture<SqlFixture>
{
    public static TheoryData<string, string> ProtectedEndpoints => new()
    {
        { "GET", "/" }, { "GET", "/Reservations" }, { "GET", "/Reservations/Details/" + Guid.Empty },
        { "POST", "/Reservations/Approve" }, { "POST", "/Reservations/Reject" }, { "POST", "/Reservations/Cancel" },
        { "GET", "/Equipments" }, { "GET", "/EquipmentCategories" }, { "GET", "/Maintenance" },
        { "GET", "/Staff" }, { "POST", "/Staff/Create" }, { "POST", "/Equipments/Create" },
        { "GET", "/Reservations/CreateTest" }, { "POST", "/Reservations/CreateTest" }
    };
    public static TheoryData<string, string> AdminEndpoints => new()
    {
        { "GET", "/Equipments/Create" }, { "POST", "/Equipments/Create" },
        { "GET", "/Equipments/Edit/" + Guid.Empty }, { "POST", "/Equipments/Edit/" + Guid.Empty },
        { "GET", "/Equipments/Delete/" + Guid.Empty }, { "POST", "/Equipments/Delete/" + Guid.Empty },
        { "GET", "/EquipmentCategories/Create" }, { "POST", "/EquipmentCategories/Create" },
        { "GET", "/EquipmentCategories/Edit/" + Guid.Empty }, { "POST", "/EquipmentCategories/Edit/" + Guid.Empty },
        { "GET", "/EquipmentCategories/Delete/" + Guid.Empty }, { "POST", "/EquipmentCategories/Delete/" + Guid.Empty },
        { "GET", "/Maintenance/Create" }, { "POST", "/Maintenance/Create" }, { "POST", "/Maintenance/Cancel" },
        { "GET", "/Staff" }, { "GET", "/Staff/Create" }, { "POST", "/Staff/Create" },
        { "GET", "/Staff/Edit/test" }, { "POST", "/Staff/Edit/test" }, { "POST", "/Staff/SetStatus" },
        { "GET", "/Staff/Delete/test" }, { "POST", "/Staff/Delete/test" },
        { "GET", "/Reservations/CreateTest" }, { "POST", "/Reservations/CreateTest" }
    };

    [Theory, MemberData(nameof(ProtectedEndpoints))]
    public async Task Anonymous_is_challenged_for_protected_GET_and_POST(string method, string url)
    {
        using var host = sql.Host(); using var client = host.Client();
        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory, MemberData(nameof(AdminEndpoints))]
    public async Task Staff_is_forbidden_from_admin_GET_and_POST(string method, string url)
    {
        using var host = sql.Host(); using var client = host.Client("Staff");
        // A valid token prevents antiforgery rejection from masking the authorization result.
        var token = await Token(client, "/Identity/Account/Login");
        using var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (method == "POST") request.Content = Form(token);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task Test_creation_returns_404_outside_development_for_GET_and_POST(string environment)
    {
        using var host = sql.Host(environment); using var client = host.Client("Admin");
        var token = await Token(client, "/Equipments/Create");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Reservations/CreateTest")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/Reservations/CreateTest", Form(token))).StatusCode);
    }

    [Fact]
    public async Task Staff_can_render_review_and_submit_decision_with_antiforgery()
    {
        var r = await SeedRequest();
        using var host = sql.Host(); using var client = host.Client("Staff");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Reservations")).StatusCode);
        var html = await client.GetStringAsync("/Reservations/Details/" + r.Id);
        Assert.Contains("Approve reservation", html); Assert.Contains("name=\"rowVersion\"", html);
        var token = ExtractToken(html);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/Reservations/Approve/" + r.Id,
            new FormUrlEncodedContent(new Dictionary<string, string> { ["rowVersion"] = Convert.ToBase64String(r.RowVersion) }))).StatusCode);
        var response = await client.PostAsync("/Reservations/Approve/" + r.Id,
            Form(token, ("rowVersion", Convert.ToBase64String(r.RowVersion))));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        await using var db = sql.Context();
        Assert.Equal(ReservationStatus.Approved, (await db.Reservations.FindAsync(r.Id))!.Status);
        Assert.Contains("Approved total", await client.GetStringAsync("/Reservations/Details/" + r.Id));
    }

    [Fact]
    public async Task Development_admin_creation_validates_forms_and_creates_only_requested_stock()
    {
        var existing = await SeedRequest();
        using var host = sql.Host(); using var client = host.Client("Admin");
        var token = await Token(client, "/Reservations/CreateTest");
        await using var db = sql.Context();
        var equipmentId = await db.ReservationItems.Where(i => i.ReservationId == existing.Id).Select(i => i.EquipmentId).SingleAsync();
        var email = Guid.NewGuid().ToString("N") + "@example.test";
        var fields = new[] { ("EquipmentId", equipmentId.ToString()), ("CustomerName", "HTTP customer"),
            ("CustomerEmail", email), ("StartDate", existing.StartDate.ToString("yyyy-MM-dd")),
            ("EndDate", existing.EndDate.ToString("yyyy-MM-dd")), ("Quantity", "0") };
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/Reservations/CreateTest", Form(token, fields))).StatusCode);
        Assert.False(await db.Reservations.AnyAsync(r => r.CustomerEmail == email));
        fields[^1] = ("Quantity", "100000"); // Requests may exceed current stock; they hold none.
        Assert.Equal(HttpStatusCode.Redirect, (await client.PostAsync("/Reservations/CreateTest", Form(token, fields))).StatusCode);
        var created = await db.Reservations.SingleAsync(r => r.CustomerEmail == email);
        Assert.Equal(ReservationStatus.Requested, created.Status); Assert.Null(created.ApprovedTotal);
        var availability = await new GearShare.Admin.Services.EquipmentAvailabilityService(db)
            .GetAsync(equipmentId, existing.StartDate, existing.EndDate);
        Assert.Equal(10, availability.AvailableQuantity);
    }

    [Fact]
    public async Task Public_registration_is_blocked_for_get_and_post()
    {
        using var host = sql.Host();
        using var client = host.Client();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Identity/Account/Register")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/Identity/Account/Register",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["Input.Email"] = "public@example.test" }))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/Reservations")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/Staff")).StatusCode);
    }

    private async Task<Reservation> SeedRequest()
    {
        await using var db = sql.Context();
        var equipment = new Equipment { Id = Guid.NewGuid(), SKU = Guid.NewGuid().ToString("N"), Name = "HTTP Camera",
            Category = new EquipmentCategory { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString("N") },
            TotalQuantity = 10, DailyPrice = 15m };
        var r = new Reservation { Id = Guid.NewGuid(), CustomerId = "http-test", CustomerName = "HTTP customer",
            CustomerEmail = "http@example.test", StartDate = DateOnly.FromDateTime(DateTime.Today).AddDays(10),
            EndDate = DateOnly.FromDateTime(DateTime.Today).AddDays(12), Items = new List<ReservationItem> {
                new() { Id = Guid.NewGuid(), Equipment = equipment, EquipmentName = equipment.Name, EquipmentSKU = equipment.SKU, Quantity = 2 } } };
        db.Add(r); await db.SaveChangesAsync(); return r;
    }

    private static async Task<string> Token(HttpClient client, string url) => ExtractToken(await client.GetStringAsync(url));
    private static string ExtractToken(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, "Rendered form must include an antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
    private static FormUrlEncodedContent Form(string token, params (string Key, string Value)[] values)
    {
        var fields = values.ToDictionary(x => x.Key, x => x.Value);
        fields["__RequestVerificationToken"] = token; return new(fields);
    }
}

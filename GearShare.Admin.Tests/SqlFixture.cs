using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using GearShare.Admin.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace GearShare.Admin.Tests;

public sealed class SqlFixture : IAsyncLifetime
{
    private readonly string databaseName = "GearShare_AdminTests_" + Guid.NewGuid().ToString("N");
    public string ConnectionString { get; private set; } = "";
    public string AdminRoot { get; } = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../GearShare.Admin"));
    // AddDefaultIdentity configures 128-character login/token keys in the real app.
    private static readonly ServiceProvider IdentityServices = new ServiceCollection()
        .Configure<IdentityOptions>(options => options.Stores.MaxLengthForKeys = 128).BuildServiceProvider();
    internal static DbContextOptions<ApplicationDbContext> Options(string connection) =>
        new DbContextOptionsBuilder<ApplicationDbContext>().UseApplicationServiceProvider(IdentityServices)
            .UseSqlServer(connection, sql => sql.CommandTimeout(30)).Options;
    public ApplicationDbContext Context() => new(Options(ConnectionString));

    public async Task InitializeAsync()
    {
        // Read local settings and secrets without ever logging their contents.
        var config = new ConfigurationBuilder().SetBasePath(AdminRoot)
            .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Development.json", true)
            .AddUserSecrets<GearShare.Admin.Program>(true).AddEnvironmentVariables().Build();
        var builder = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable("GEARSHARE_TEST_SQL") ?? config.GetConnectionString("DefaultConnection"))
        {
            InitialCatalog = databaseName,
            ConnectTimeout = 15
        };
        ConnectionString = builder.ConnectionString;
        await using var db = Context();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrEmpty(ConnectionString)) return;
        var actual = new SqlConnectionStringBuilder(ConnectionString).InitialCatalog;
        if (actual != databaseName || !actual.StartsWith("GearShare_AdminTests_", StringComparison.Ordinal))
            throw new InvalidOperationException("Refusing to delete a database not owned by this fixture.");
        await using var db = Context();
        await db.Database.EnsureDeletedAsync();
    }

    public TestHost Host(string environment = "Development") => new(this, environment);
}

public sealed class TestHost(SqlFixture fixture, string environment) : WebApplicationFactory<GearShare.Admin.Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseContentRoot(fixture.AdminRoot).UseEnvironment(environment);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = fixture.ConnectionString,
            ["SeedAdmin:Email"] = "", ["SeedAdmin:Password"] = ""
        }));
        builder.ConfigureTestServices(services =>
        {
            // Program captures the connection string before WebApplicationFactory's
            // configuration callback. Replace EF registrations before startup seeding.
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(fixture.ConnectionString));
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
                options.DefaultForbidScheme = "Test";
            }).AddScheme<AuthenticationSchemeOptions, TestAuth>("Test", _ => { });
            services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Error));
        });
    }

    public HttpClient Client(string? role = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost")
        });
        using var scope = Services.CreateScope();
        var configured = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.GetDbConnection().Database;
        if (configured != new SqlConnectionStringBuilder(fixture.ConnectionString).InitialCatalog)
            throw new InvalidOperationException($"HTTP host database isolation failed: {configured}");
        if (role != null) client.DefaultRequestHeaders.Add("X-Test-Role", role);
        return client;
    }
}

public sealed class TestAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var role = Request.Headers["X-Test-Role"].ToString();
        if (role.Length == 0) return Task.FromResult(AuthenticateResult.NoResult());
        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "regression-reviewer"),
            new Claim(ClaimTypes.Name, "Regression reviewer"), new Claim(ClaimTypes.Role, role) }, Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    { Response.StatusCode = (int)HttpStatusCode.Unauthorized; return Task.CompletedTask; }
    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    { Response.StatusCode = (int)HttpStatusCode.Forbidden; return Task.CompletedTask; }
}

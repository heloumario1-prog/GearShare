using GearShare.Admin.Data;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using GearShare.Admin.Services;
using GearShare.Admin.Services.Messaging;
using RabbitMQ.Client;

namespace GearShare.Admin
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Configure the Admin application's database.
            var connectionString =
                builder.Configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "Connection string 'DefaultConnection' not found.");

            builder.Services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(connectionString));

            builder.Services.AddDatabaseDeveloperPageExceptionFilter();

            // Configure Identity with support for user roles.
            builder.Services.AddDefaultIdentity<IdentityUser>(options =>
                options.SignIn.RequireConfirmedAccount = true)
                .AddRoles<IdentityRole>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            const string applicationName = "GearShare.Admin";
            var dataProtection = builder.Services.AddDataProtection()
                .SetApplicationName(applicationName);
            var keyDirectory = builder.Configuration["DataProtection:KeyDirectory"];
            if (!string.IsNullOrWhiteSpace(keyDirectory))
            {
                dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
            }

            // Browser cookies are scoped by host and path, so localhost ports share them.
            builder.Services.ConfigureApplicationCookie(options => options.Cookie.Name = $"{applicationName}.Auth");
            builder.Services.ConfigureExternalCookie(options => options.Cookie.Name = $"{applicationName}.External");
            builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme,
                options => options.Cookie.Name = $"{applicationName}.TwoFactorUserId");
            builder.Services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme,
                options => options.Cookie.Name = $"{applicationName}.TwoFactorRememberMe");
            builder.Services.AddAntiforgery(options => options.Cookie.Name = $"{applicationName}.Antiforgery");
            builder.Services.Configure<CookieTempDataProviderOptions>(
                options => options.Cookie.Name = $"{applicationName}.TempData");

            builder.Services.AddControllersWithViews();
            builder.Services.AddScoped<GearShare.Admin.Repositories.IReportingRepository, GearShare.Admin.Repositories.ReportingRepository>();
            builder.Services.AddScoped<ReportingService>();
            builder.Services.AddScoped<GearShare.Admin.Repositories.IDashboardRepository, GearShare.Admin.Repositories.DashboardRepository>();
            builder.Services.AddSignalR();
            builder.Services.AddScoped<StaffNotificationService>();
            builder.Services.AddScoped<EquipmentAvailabilityService>();
            builder.Services.AddScoped<BookingCancellationService>();
            builder.Services.AddScoped<BookingWithdrawalService>();
            builder.Services.AddScoped<SimulatedSupplierAdapter>();
            builder.Services.AddScoped<RentalOfferService>();
            builder.Services.AddScoped<BookingAcceptanceService>();

            // Payment processing
            builder.Services.AddScoped<BookingPaymentService>();

            // Automatic booking expiration
            builder.Services.AddHostedService<BookingExpirationService>();
            builder.Services.AddScoped<CatalogueEventService>();
            builder.Services.AddScoped<CatalogueSyncService>();
            builder.Services.AddScoped<AdminInboxProcessor>();
            builder.Services.AddSingleton(sp =>
            {
                var config = sp.GetRequiredService<IConfiguration>();

                return new ConnectionFactory
                {
                    HostName = config["RabbitMQ:HostName"] ?? "localhost",

                    Port = int.TryParse(
                        config["RabbitMQ:Port"], out int port)
                        ? port : 5672,

                    UserName = config["RabbitMQ:UserName"] ?? string.Empty,
                    Password = config["RabbitMQ:Password"] ?? string.Empty,

                    AutomaticRecoveryEnabled = true,
                    TopologyRecoveryEnabled = true,
                    NetworkRecoveryInterval = TimeSpan.FromSeconds(5),

                    ClientProvidedName = "GearShare.Admin"
                };
            });

            builder.Services.AddSingleton<RabbitMqConnectionManager>();

            builder.Services.AddHostedService(sp =>
                sp.GetRequiredService<RabbitMqConnectionManager>());
            builder.Services.AddHostedService<OutboxPublisher>();
            builder.Services.AddHostedService<AdminInboxConsumer>();

            // /health: database must be reachable; a lost broker connection is
            // Degraded because the Outbox keeps messages until it returns.
            builder.Services.AddHealthChecks()
                .AddCheck<DatabaseHealthCheck>("database")
                .AddCheck<RabbitMqHealthCheck>("rabbitmq");
            // Recheck Identity security stamps on each authenticated request.
            // This makes disabled/deleted accounts lose existing access promptly.
            builder.Services.Configure<SecurityStampValidatorOptions>(options =>
            {
                options.ValidationInterval = TimeSpan.Zero;
            });
            var app = builder.Build();

            // Create the initial Identity roles.
            using (var scope = app.Services.CreateScope())
            {
                await IdentitySeeder.SeedRolesAsync(scope.ServiceProvider);

                await IdentitySeeder.SeedAdminAsync(
                    scope.ServiceProvider,
                    app.Configuration);
            }

            // Configure error handling.
            if (app.Environment.IsDevelopment())
            {
                app.UseMigrationsEndPoint();
            }
            else
            {
                app.UseExceptionHandler("/Home/Error");
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            // Public registration is disabled in the staff application.
            app.Use(async (context, next) =>
            {
                if (context.Request.Path.StartsWithSegments("/Identity/Account/Register"))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await next();
            });
            app.UseRouting();

            // Identify the signed-in user before checking permissions.
            app.UseAuthentication();
            app.UseAuthorization();

            app.MapHub<GearShare.Admin.Hubs.StaffNotificationHub>("/hubs/staff-notifications", options => options.CloseOnAuthenticationExpiration = true).RequireAuthorization();
            app.MapHealthChecks("/health").AllowAnonymous();
            app.MapStaticAssets();

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}")
                .WithStaticAssets();

            app.MapRazorPages()
                .WithStaticAssets();

            app.Run();
        }
    }
}


using GearShare.Client.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using GearShare.Client.Services;
using GearShare.Client.Services.Messaging;
using RabbitMQ.Client;

namespace GearShare.Client
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Logging.AddFilter(
                "Microsoft.EntityFrameworkCore.Database.Command",
                LogLevel.Warning);

            // Database
            var connectionString =
                builder.Configuration.GetConnectionString(
                    "DefaultConnection")
                ?? throw new InvalidOperationException(
                    "Connection string 'DefaultConnection' not found.");

            builder.Services.AddDbContext<ApplicationDbContext>(
                options => options.UseSqlServer(connectionString));

            builder.Services.AddDatabaseDeveloperPageExceptionFilter();

            // Authentication
            builder.Services.AddDefaultIdentity<IdentityUser>(
                options =>
                    options.SignIn.RequireConfirmedAccount = true)
                .AddEntityFrameworkStores<ApplicationDbContext>();

            builder.Services.ConfigureApplicationCookie(options =>
            {
                options.Cookie.Name = "GearShare.Client.Auth";
            });

            builder.Services.AddControllersWithViews();

            // Rental services
            builder.Services.AddScoped<RentalCancellationPolicy>();

            builder.Services.AddScoped<
                IEquipmentCatalogService,
                EfEquipmentCatalogService>();

            builder.Services.AddScoped<
                IReservationPricingService,
                ReservationPricingService>();

            // NEW: Gemini AI recommendations
            builder.Services.AddHttpClient<GeminiRecommendationService>(
                client =>
                {
                    client.BaseAddress = new Uri(
                        "https://generativelanguage.googleapis.com/");

                    client.Timeout = TimeSpan.FromSeconds(30);
                });

            // RabbitMQ
            builder.Services.AddSingleton(sp =>
            {
                var config =
                    sp.GetRequiredService<IConfiguration>();

                return new ConnectionFactory
                {
                    HostName =
                        config["RabbitMQ:HostName"] ?? "localhost",

                    Port = int.TryParse(
                        config["RabbitMQ:Port"], out int port)
                            ? port
                            : 5672,

                    UserName =
                        config["RabbitMQ:UserName"] ?? string.Empty,

                    Password =
                        config["RabbitMQ:Password"] ?? string.Empty,

                    AutomaticRecoveryEnabled = true,
                    TopologyRecoveryEnabled = true,

                    NetworkRecoveryInterval =
                        TimeSpan.FromSeconds(5),

                    ClientProvidedName = "GearShare.Client"
                };
            });

            builder.Services.AddSingleton<RabbitMqConnectionManager>();

            builder.Services.AddHostedService(sp =>
                sp.GetRequiredService<RabbitMqConnectionManager>());

            builder.Services.AddHostedService<OutboxPublisher>();

            builder.Services.AddScoped<CatalogInboxProcessor>();
            builder.Services.AddHostedService<CatalogInboxConsumer>();

            builder.Services.AddScoped<RentalOfferInboxProcessor>();
            builder.Services.AddScoped<RentalBookingInboxProcessor>();
            builder.Services.AddScoped<BookingStatusInboxProcessor>();

            builder.Services.AddScoped<RentalCancellationInboxProcessor>();
            builder.Services.AddScoped<RentalReservationWithdrawalInboxProcessor>();
            builder.Services.AddScoped<RentalStatusInboxProcessor>();

            var app = builder.Build();

            // HTTP request pipeline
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
            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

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

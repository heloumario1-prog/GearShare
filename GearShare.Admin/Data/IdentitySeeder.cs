using Microsoft.AspNetCore.Identity;

namespace GearShare.Admin.Data
{
    public static class IdentitySeeder
    {
        public static async Task SeedRolesAsync(
            IServiceProvider serviceProvider)
        {
            var roleManager =
                serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();

            string[] roleNames = { "Admin", "Staff", "Manager" };

            foreach (var roleName in roleNames)
            {
                if (await roleManager.RoleExistsAsync(roleName))
                {
                    continue;
                }

                var result = await roleManager.CreateAsync(
                    new IdentityRole(roleName));

                EnsureSucceeded(result, $"create role '{roleName}'");
            }
        }

        public static async Task SeedAdminAsync(
            IServiceProvider serviceProvider,
            IConfiguration configuration)
        {
            var email = configuration["SeedAdmin:Email"]?.Trim();
            var password = configuration["SeedAdmin:Password"];

            // Allow other developers to run the application
            // without configuring a seed administrator.
            if (string.IsNullOrWhiteSpace(email) &&
                string.IsNullOrWhiteSpace(password))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    "Configure both SeedAdmin:Email and SeedAdmin:Password.");
            }

            var userManager =
                serviceProvider.GetRequiredService<UserManager<IdentityUser>>();

            var user = await userManager.FindByEmailAsync(email);

            if (user == null)
            {
                user = new IdentityUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true
                };

                var createResult =
                    await userManager.CreateAsync(user, password);

                EnsureSucceeded(
                    createResult,
                    "create the seed administrator account");
            }

            // Assign Admin only to the account explicitly
            // selected in the local seed configuration.
            if (!await userManager.IsInRoleAsync(user, "Admin"))
            {
                var roleResult =
                    await userManager.AddToRoleAsync(user, "Admin");

                EnsureSucceeded(
                    roleResult,
                    "assign the Admin role");
            }
        }

        private static void EnsureSucceeded(
            IdentityResult result,
            string operation)
        {
            if (result.Succeeded)
            {
                return;
            }

            var errors = string.Join(
                "; ",
                result.Errors.Select(error => error.Description));

            throw new InvalidOperationException(
                $"Failed to {operation}: {errors}");
        }
    }
}
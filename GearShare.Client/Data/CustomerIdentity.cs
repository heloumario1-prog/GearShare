using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GearShare.Client.Data;

public static class CustomerRoles
{
    /// <summary>The only role in the Client application.</summary>
    public const string Customer = "Customer";
}

/// <summary>
/// Gives every account created in the Client application the Customer
/// role. Identity UI's Register page calls CreateAsync, so registration
/// needs no scaffolded page to assign the role.
/// </summary>
public sealed class CustomerUserManager(
    IUserStore<IdentityUser> store,
    IOptions<IdentityOptions> optionsAccessor,
    IPasswordHasher<IdentityUser> passwordHasher,
    IEnumerable<IUserValidator<IdentityUser>> userValidators,
    IEnumerable<IPasswordValidator<IdentityUser>> passwordValidators,
    ILookupNormalizer keyNormalizer,
    IdentityErrorDescriber errors,
    IServiceProvider services,
    ILogger<UserManager<IdentityUser>> logger)
    : UserManager<IdentityUser>(store, optionsAccessor, passwordHasher, userValidators,
        passwordValidators, keyNormalizer, errors, services, logger)
{
    public override async Task<IdentityResult> CreateAsync(IdentityUser user)
    {
        var result = await base.CreateAsync(user);
        if (!result.Succeeded)
        {
            return result;
        }

        var roleResult = await AddToRoleAsync(user, CustomerRoles.Customer);
        if (!roleResult.Succeeded)
        {
            // Do not leave an account that can sign in but cannot use the site.
            await DeleteAsync(user);
            return roleResult;
        }

        return result;
    }
}

public static class CustomerIdentitySeeder
{
    /// <summary>
    /// Creates the Customer role and assigns it to existing accounts that
    /// were registered before the role existed. Idempotent; deletes nothing.
    /// </summary>
    public static async Task SeedAsync(IServiceProvider services, ILogger logger)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(CustomerRoles.Customer))
        {
            var created = await roleManager.CreateAsync(new IdentityRole(CustomerRoles.Customer));
            if (!created.Succeeded)
            {
                throw new InvalidOperationException(
                    "Could not create the Customer role: " +
                    string.Join("; ", created.Errors.Select(e => e.Description)));
            }
        }

        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
        var withRole = (await userManager.GetUsersInRoleAsync(CustomerRoles.Customer))
            .Select(u => u.Id).ToHashSet();
        var missing = await userManager.Users
            .Where(u => !withRole.Contains(u.Id))
            .ToListAsync();

        foreach (var user in missing)
        {
            var added = await userManager.AddToRoleAsync(user, CustomerRoles.Customer);
            if (!added.Succeeded)
            {
                logger.LogWarning("Could not assign the Customer role to user {UserId}.", user.Id);
            }
        }

        if (missing.Count > 0)
        {
            logger.LogInformation("Assigned the Customer role to {Count} existing account(s).", missing.Count);
        }
    }
}

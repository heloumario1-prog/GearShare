using GearShare.Admin.Data;
using GearShare.Admin.Hubs;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
namespace GearShare.Admin.Services;
public sealed class StaffNotificationService(ApplicationDbContext db, UserManager<IdentityUser> users, IHubContext<StaffNotificationHub> hub)
{
    public async Task NotifyAsync(Guid id, CancellationToken ct)
    {
        if (!await db.Notifications.AsNoTracking().AnyAsync(x => x.Id == id, ct)) return;
        var recipients = (await users.GetUsersInRoleAsync("Admin")).Concat(await users.GetUsersInRoleAsync("Staff")).Concat(await users.GetUsersInRoleAsync("Manager"))
            .Where(x => x.EmailConfirmed && !(x.LockoutEnabled && x.LockoutEnd > DateTimeOffset.UtcNow))
            .Select(x => x.Id).Distinct().ToList();
        if (recipients.Count > 0)
            await hub.Clients.Users(recipients).SendAsync("StaffNotificationChanged", ct);
    }
}

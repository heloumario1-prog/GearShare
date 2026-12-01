using GearShare.Admin.Data;
using GearShare.Admin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;
namespace GearShare.Admin.Controllers;
[Authorize(Roles = "Admin,Staff,Manager")]
public sealed class NotificationsController(ApplicationDbContext db, UserManager<IdentityUser> users) : Controller
{
    private string? UserId => users.GetUserId(User);
    private IQueryable<StaffNotification> Unread(string id) => db.Notifications.Where(n => !db.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserId == id));
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, CancellationToken ct = default)
    {
        if (UserId is not string id) return Challenge();
        page = Math.Clamp(page, 1, 100000);
        var rows = await db.Notifications.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * 30).Take(31).ToListAsync(ct);
        var ids = rows.Select(x => x.Id).ToList();
        ViewBag.ReadIds = (await db.NotificationReads.Where(x => x.UserId == id && ids.Contains(x.NotificationId)).Select(x => x.NotificationId).ToListAsync(ct)).ToHashSet();
        ViewBag.Page = page; ViewBag.HasNext = rows.Count > 30;
        return View(rows.Take(30).ToList());
    }
    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Feed(CancellationToken ct)
    {
        if (UserId is not string id) return Challenge();
        var unread = Unread(id).AsNoTracking();
        var count = await unread.CountAsync(ct);
        var items = await unread.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Take(20)
            .Select(x => new { x.Id, x.Title, Message = "Review the latest information in the operations workspace." }).ToListAsync(ct);
        return Json(new { count, items });
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Open(Guid id, CancellationToken ct)
    {
        if (UserId is not string user) return Challenge();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (!await db.Notifications.AnyAsync(x => x.Id == id, ct)) return NotFound();
        if (!await db.NotificationReads.AnyAsync(x => x.NotificationId == id && x.UserId == user, ct))
        {
            db.NotificationReads.Add(new StaffNotificationRead { NotificationId = id, UserId = user });
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        return RedirectToAction("Index", "Reservations");
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAll(CancellationToken ct)
    {
        if (UserId is not string id) return Challenge();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        // Parameterized set-based insert; read state is independent for each staff member.
        await db.Database.ExecuteSqlInterpolatedAsync($@"INSERT INTO NotificationReads (NotificationId, UserId)
            SELECT n.Id, {id} FROM Notifications n
            WHERE NOT EXISTS (SELECT 1 FROM NotificationReads r WHERE r.NotificationId = n.Id AND r.UserId = {id})", ct);
        await tx.CommitAsync(ct);
        return RedirectToAction(nameof(Index));
    }
}

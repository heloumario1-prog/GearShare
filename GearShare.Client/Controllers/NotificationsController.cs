using GearShare.Client.Data;
using GearShare.Client.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Controllers;

[Authorize(Roles = CustomerRoles.Customer)]
public sealed class NotificationsController(ApplicationDbContext db, UserManager<IdentityUser> users) : Controller
{
    private string? CustomerId => users.GetUserId(User);
    private IQueryable<CustomerNotification> Owned(string id) => db.Notifications.Where(x => x.CustomerId == id);

    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, CancellationToken ct = default)
    {
        if (CustomerId is not string id) return Challenge();
        page = Math.Clamp(page, 1, 100000);
        var rows = await Owned(id).AsNoTracking().OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id).Skip((page - 1) * 30).Take(31).ToListAsync(ct);
        ViewBag.Page = page;
        ViewBag.HasNext = rows.Count > 30;
        return View(rows.Take(30).ToList());
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Feed(CancellationToken ct)
    {
        if (CustomerId is not string id) return Challenge();
        var unread = Owned(id).AsNoTracking().Where(x => x.ReadAtUtc == null);
        var count = await unread.CountAsync(ct);
        var items = await unread.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Take(20).Select(x => new { x.Id, x.Title, x.Message, x.InquiryId }).ToListAsync(ct);
        return Json(new { count, items });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Open(Guid id, CancellationToken ct)
    {
        if (CustomerId is not string customer) return Challenge();
        var row = await Owned(customer).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row == null) return NotFound();
        row.ReadAtUtc ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return RedirectToAction("Details", "RentalBasket", new { id = row.InquiryId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAll(CancellationToken ct)
    {
        if (CustomerId is not string id) return Challenge();
        var now = DateTime.UtcNow;
        await Owned(id).Where(x => x.ReadAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReadAtUtc, (DateTime?)now), ct);
        return RedirectToAction(nameof(Index));
    }
}

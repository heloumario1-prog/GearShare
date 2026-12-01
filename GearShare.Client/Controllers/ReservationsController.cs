
using GearShare.Client.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Controllers;

[Authorize(Roles = CustomerRoles.Customer)]
public class ReservationsController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        string? customerId = userManager.GetUserId(User);

        if (string.IsNullOrWhiteSpace(customerId))
        {
            return Challenge();
        }

        var reservations = await context.Reservations
            .AsNoTracking()
            .Include(r => r.Equipment)
            .Where(r => r.CustomerId == customerId)
            .OrderByDescending(r => r.CreatedAtUtc)
            .ToListAsync();

        return View(reservations);
    }
}

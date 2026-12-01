using GearShare.Client.Data;
using GearShare.Client.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Controllers;

/// <summary>
/// "Bookings" page: the customer's confirmed bookings (offer accepted and
/// approved by Admin), with payment and pickup/return progress.
/// It reads the RabbitMQ-fed RentalBookings and RentalFulfillments tables;
/// the older Reservations table is no longer written by any workflow.
/// </summary>
[Authorize(Roles = CustomerRoles.Customer)]
public class ReservationsController(
    ApplicationDbContext context,
    UserManager<IdentityUser> userManager) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        string? customerId = userManager.GetUserId(User);

        if (string.IsNullOrWhiteSpace(customerId))
        {
            return Challenge();
        }

        var bookings = await context.RentalBookings
            .AsNoTracking()
            .Where(b => b.Inquiry.CustomerId == customerId)
            .OrderByDescending(b => b.ConfirmedAtUtc)
            .Select(b => new
            {
                b.InquiryId,
                b.BookingId,
                b.Inquiry.StartDate,
                b.Inquiry.EndDate,
                b.Total,
                b.Currency,
                b.Status,
                b.ScheduledPickupAtUtc,
                b.PaymentDueAtUtc,
                Items = b.Items.OrderBy(i => i.EquipmentName)
                    .Select(i => i.EquipmentName + " × " + i.Quantity).ToList()
            })
            .ToListAsync(cancellationToken);

        var bookingIds = bookings.Select(b => b.BookingId).ToList();
        var rentals = await context.RentalFulfillments
            .AsNoTracking()
            .Where(f => bookingIds.Contains(f.BookingId))
            .ToDictionaryAsync(f => f.BookingId, f => f.Status, cancellationToken);

        var model = bookings.Select(b => new BookingListItem(
                b.InquiryId, b.BookingId, b.StartDate, b.EndDate, b.Total, b.Currency, b.Status,
                rentals.TryGetValue(b.BookingId, out var rental) ? rental : null,
                b.ScheduledPickupAtUtc, b.PaymentDueAtUtc, b.Items))
            .ToList();

        return View(model);
    }
}

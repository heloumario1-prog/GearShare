using GearShare.Admin.Data;
using GearShare.Admin.Models;
using Microsoft.EntityFrameworkCore;
namespace GearShare.Admin.Repositories;
public interface IDashboardRepository { Task<AdminDashboardViewModel> ReadAsync(); }
public sealed class DashboardRepository(ApplicationDbContext _context) : IDashboardRepository
{
    public async Task<AdminDashboardViewModel> ReadAsync()
    {
            var equipment = _context.Equipment.AsNoTracking();
            var categories = _context.EquipmentCategories.AsNoTracking();

            var model = new AdminDashboardViewModel
            {
                EquipmentCount = await equipment.CountAsync(),

                ActiveEquipmentCount = await equipment
                    .CountAsync(e => e.IsActive),

                InactiveEquipmentCount = await equipment
                    .CountAsync(e => !e.IsActive),

                TotalUnitsOwned = await equipment
                    .SumAsync(e => (long?)e.TotalQuantity) ?? 0,

                CategoryCount = await categories.CountAsync(),

                ActiveCategoryCount = await categories
                    .CountAsync(c => c.IsActive),

                ZeroStockEquipmentCount = await equipment
                    .CountAsync(e => e.IsActive && e.TotalQuantity == 0),

                EquipmentPreview = await equipment
                    .Include(e => e.Category)
                    .OrderBy(e => e.Name)
                    .ThenBy(e => e.Id)
                    .Take(5)
                    .ToListAsync()
            };

        var reservations = _context.Reservations.AsNoTracking();
        model.PendingReviewCount = await reservations.CountAsync(r => r.Status == ReservationStatus.Requested);
        model.AwaitingPaymentCount = await reservations.CountAsync(r =>
            r.Status == ReservationStatus.Approved && r.BookingStatus == GearShare.Contracts.BookingStatus.AwaitingPayment);
        model.OpenCancellationRequestCount = await reservations.CountAsync(r =>
            r.CancellationRequestedAtUtc != null && r.CancellationDecidedAtUtc == null);
        model.ActiveRentalCount = await _context.Rentals.AsNoTracking()
            .CountAsync(r => r.Status != RentalStatus.Returned);
        model.LatestReservations = await reservations
            .Include(r => r.Items)
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenBy(r => r.Id)
            .Take(6)
            .ToListAsync();

        return model;
    }
}

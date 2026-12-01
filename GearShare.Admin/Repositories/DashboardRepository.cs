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

        return model;
    }
}

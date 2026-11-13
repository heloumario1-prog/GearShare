using GearShare.Admin.Data;
using GearShare.Admin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace GearShare.Admin.Controllers
{
    [Authorize(Roles = "Admin,Staff")]
    public class HomeController : Controller
    {
        private readonly ApplicationDbContext _context;

        public HomeController(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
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

            return View(model);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [AllowAnonymous]
        [ResponseCache(
            Duration = 0,
            Location = ResponseCacheLocation.None,
            NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel
            {
                RequestId = Activity.Current?.Id
                    ?? HttpContext.TraceIdentifier
            });
        }
    }
}
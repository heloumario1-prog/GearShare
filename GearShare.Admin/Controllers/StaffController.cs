using GearShare.Admin.Data;
using GearShare.Admin.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Controllers
{
    [Authorize(Roles = "Admin")]
    public class StaffController : Controller
    {
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<StaffController> _logger;

        public StaffController(
            UserManager<IdentityUser> userManager,
            RoleManager<IdentityRole> roleManager,
            ApplicationDbContext context,
            ILogger<StaffController> logger)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _context = context;
            _logger = logger;
        }

        public async Task<IActionResult> Index(string? search)
        {
            var admins = await _userManager.GetUsersInRoleAsync("Admin");
            var staff = await _userManager.GetUsersInRoleAsync("Staff");

            var adminIds = admins
                .Select(user => user.Id)
                .ToHashSet();

            var accounts = admins
                .Concat(staff)
                .GroupBy(user => user.Id)
                .Select(group => group.First())
                .Select(user => new StaffAccountViewModel
                {
                    Email = user.Email ?? user.UserName ?? "",
                    Role = adminIds.Contains(user.Id) ? "Admin" : "Staff",
                    EmailConfirmed = user.EmailConfirmed
                })
                .ToList();

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                accounts = accounts
                    .Where(account => account.Email.Contains(
                        search,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            ViewData["Search"] = search;

            return View(accounts
                .OrderBy(account => account.Email)
                .ToList());
        }

        public IActionResult Create()
        {
            return View(new CreateStaffViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            CreateStaffViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return InvalidCreate(model);
            }

            model.Email = model.Email.Trim();

            var existing = await _userManager.FindByEmailAsync(model.Email);

            if (existing != null)
            {
                ModelState.AddModelError(
                    nameof(model.Email),
                    "An account with this email already exists.");

                return InvalidCreate(model);
            }

            if (!await _roleManager.RoleExistsAsync("Staff"))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "The Staff role is missing. Check the role seeder.");

                return InvalidCreate(model);
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var user = new IdentityUser
                {
                    UserName = model.Email,
                    Email = model.Email,

                    // This account is provisioned by an authorized Admin.
                    // It can sign in without the public confirmation flow.
                    EmailConfirmed = true,
                    LockoutEnabled = true
                };

                var createResult = await _userManager.CreateAsync(
                    user,
                    model.Password);

                if (!createResult.Succeeded)
                {
                    AddIdentityErrors(createResult);
                    await transaction.RollbackAsync();
                    return InvalidCreate(model);
                }

                var roleResult = await _userManager.AddToRoleAsync(
                    user,
                    "Staff");

                if (!roleResult.Succeeded)
                {
                    AddIdentityErrors(roleResult);
                    await transaction.RollbackAsync();
                    return InvalidCreate(model);
                }

                await transaction.CommitAsync();

                TempData["Success"] =
                    $"Staff account created for {model.Email}.";

                return RedirectToAction(nameof(Index));
            }
            catch (DbUpdateException ex)
            {
                await transaction.RollbackAsync();

                _logger.LogError(
                    ex,
                    "Could not save the new staff account.");

                ModelState.AddModelError(
                    string.Empty,
                    "The account could not be saved. Check whether the email is already in use and try again.");

                return InvalidCreate(model);
            }
        }

        private void AddIdentityErrors(IdentityResult result)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(
                    string.Empty,
                    error.Description);
            }
        }

        private ViewResult InvalidCreate(CreateStaffViewModel model)
        {
            model.Password = string.Empty;
            model.ConfirmPassword = string.Empty;

            ModelState.SetModelValue(
                nameof(CreateStaffViewModel.Password),
                string.Empty,
                string.Empty);

            ModelState.SetModelValue(
                nameof(CreateStaffViewModel.ConfirmPassword),
                string.Empty,
                string.Empty);

            return View("Create", model);
        }
    }
}
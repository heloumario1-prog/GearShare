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

        // GET: Staff
        public async Task<IActionResult> Index(string? search)
        {
            var admins = await _userManager.GetUsersInRoleAsync("Admin");
            var staff = await _userManager.GetUsersInRoleAsync("Staff");
            var managers = await _userManager.GetUsersInRoleAsync("Manager");
            var managerIds = managers.Select(u => u.Id).ToHashSet();

            var adminIds = admins
                .Select(user => user.Id)
                .ToHashSet();

            var accounts = admins
                .Concat(staff).Concat(managers)
                .GroupBy(user => user.Id)
                .Select(group => group.First())
                .Select(user => new StaffAccountViewModel
                {
                    Id = user.Id,
                    Email = user.Email ?? user.UserName ?? "",
                    Role = adminIds.Contains(user.Id) ? "Admin" : managerIds.Contains(user.Id) ? "Manager" : "Staff",
                    EmailConfirmed = user.EmailConfirmed,
                    IsDisabled = IsDisabled(user)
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

        // GET: Staff/Create
        public IActionResult Create()
        {
            return View(new CreateStaffViewModel());
        }

        // POST: Staff/Create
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

            if (!await _roleManager.RoleExistsAsync(model.Role))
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
                    EmailConfirmed = true,
                    LockoutEnabled = true
                };

                var createResult = await _userManager.CreateAsync(
                    user,
                    model.Password);

                if (!createResult.Succeeded)
                {
                    AddIdentityErrors(createResult);
                    return InvalidCreate(model);
                }

                var roleResult = await _userManager.AddToRoleAsync(
                    user,
                    model.Role);

                if (!roleResult.Succeeded)
                {
                    AddIdentityErrors(roleResult);
                    return InvalidCreate(model);
                }

                await transaction.CommitAsync();

                TempData["Success"] =
                    $"Staff account created for {model.Email}.";

                return RedirectToAction(nameof(Index));
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Could not create staff account.");

                ModelState.AddModelError(
                    string.Empty,
                    "The account could not be saved. Check whether the email is already in use.");

                return InvalidCreate(model);
            }
        }

        // GET: Staff/Edit/{id}
        public async Task<IActionResult> Edit(string? id)
        {
            var user = await FindManageableStaffAsync(id);

            if (user == null)
            {
                return NotFound();
            }

            return View(new EditStaffViewModel
            {
                Id = user.Id,
                Email = user.Email ?? ""
            });
        }

        // POST: Staff/Edit/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            string id,
            EditStaffViewModel model)
        {
            if (id != model.Id)
            {
                return BadRequest();
            }

            var user = await FindManageableStaffAsync(id);

            if (user == null)
            {
                return NotFound();
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            model.Email = model.Email.Trim();

            var duplicate = await _userManager
                .FindByEmailAsync(model.Email);

            if (duplicate != null && duplicate.Id != user.Id)
            {
                ModelState.AddModelError(
                    nameof(model.Email),
                    "This email belongs to another account.");

                return View(model);
            }

            // Email and username remain the same login identifier.
            user.Email = model.Email;
            user.UserName = model.Email;

            // Administrative provisioning uses confirmed accounts.
            user.EmailConfirmed = true;

            var saved = await ApplyChangeAsync(
                () => _userManager.UpdateAsync(user),
                user);

            if (!saved)
            {
                return View(model);
            }

            TempData["Success"] =
                "Staff email updated. The staff member must sign in again.";

            return RedirectToAction(nameof(Index));
        }

        // POST: Staff/SetStatus/{id}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetStatus(
            string id,
            bool? disabled)
        {
            if (!disabled.HasValue)
            {
                return BadRequest();
            }

            var user = await FindManageableStaffAsync(id);

            if (user == null)
            {
                return NotFound();
            }

            user.LockoutEnabled = true;
            user.LockoutEnd = disabled.Value
                ? DateTimeOffset.MaxValue
                : null;

            if (!disabled.Value)
            {
                user.AccessFailedCount = 0;
            }

            var saved = await ApplyChangeAsync(
                () => _userManager.UpdateAsync(user),
                user);

            if (saved)
            {
                TempData["Success"] = disabled.Value
                    ? "Staff account disabled."
                    : "Staff account reactivated.";
            }
            else
            {
                TempData["Error"] =
                    "The account status could not be changed. Refresh and try again.";
            }

            return RedirectToAction(nameof(Index));
        }

        // GET: Staff/Delete/{id}
        public async Task<IActionResult> Delete(string? id)
        {
            var user = await FindManageableStaffAsync(id);

            if (user == null)
            {
                return NotFound();
            }

            return View(new StaffAccountViewModel
            {
                Id = user.Id,
                Email = user.Email ?? user.UserName ?? "",
                Role = await _userManager.IsInRoleAsync(user, "Manager") ? "Manager" : "Staff",
                EmailConfirmed = user.EmailConfirmed,
                IsDisabled = IsDisabled(user)
            });
        }

        // POST: Staff/Delete/{id}
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var user = await FindManageableStaffAsync(id);

            if (user == null)
            {
                return NotFound();
            }

            var model = new StaffAccountViewModel
            {
                Id = user.Id,
                Email = user.Email ?? user.UserName ?? "",
                Role = await _userManager.IsInRoleAsync(user, "Manager") ? "Manager" : "Staff",
                EmailConfirmed = user.EmailConfirmed,
                IsDisabled = IsDisabled(user)
            };

            var deleted = await ApplyChangeAsync(
                () => _userManager.DeleteAsync(user));

            if (!deleted)
            {
                return View("Delete", model);
            }

            TempData["Success"] = "Staff account deleted.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<IdentityUser?> FindManageableStaffAsync(
            string? id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            // Prevent modifying your own account through this controller.
            if (id == _userManager.GetUserId(User))
            {
                return null;
            }

            var user = await _userManager.FindByIdAsync(id);

            if (user == null)
            {
                return null;
            }

            // Protect every administrator, including users with both roles.
            if (await _userManager.IsInRoleAsync(user, "Admin"))
            {
                return null;
            }

            if (!await _userManager.IsInRoleAsync(user, "Staff") && !await _userManager.IsInRoleAsync(user, "Manager"))
            {
                return null;
            }

            return user;
        }

        private static bool IsDisabled(IdentityUser user)
        {
            return user.LockoutEnabled &&
                   user.LockoutEnd == DateTimeOffset.MaxValue;
        }

        private async Task<bool> ApplyChangeAsync(
            Func<Task<IdentityResult>> change,
            IdentityUser? invalidateSessionsFor = null)
        {
            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var result = await change();

                if (!result.Succeeded)
                {
                    AddIdentityErrors(result);
                    return false;
                }

                if (invalidateSessionsFor != null)
                {
                    var stampResult =
                        await _userManager.UpdateSecurityStampAsync(
                            invalidateSessionsFor);

                    if (!stampResult.Succeeded)
                    {
                        AddIdentityErrors(stampResult);
                        return false;
                    }
                }

                await transaction.CommitAsync();
                return true;
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(
                    ex,
                    "Could not save a staff account change.");

                ModelState.AddModelError(
                    string.Empty,
                    "The change could not be saved. The account may have changed or have related records.");

                return false;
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
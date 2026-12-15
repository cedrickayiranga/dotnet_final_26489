using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stadium.Data;
using Stadium.Models;
using Stadium.Models.ViewModels;
using Stadium.Services;

namespace Stadium.Controllers
{
    // FR 6.9 Staff management — administrators only (staff can never raise their own privileges)
    [Authorize, RequirePermission(Permissions.ManageStaff)]
    public class StaffController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly ActivityLogger _activity;
        private readonly PasswordHasher<User> _hasher = new();

        public StaffController(AppDbContext db, CurrentUser me, ActivityLogger activity)
        {
            _db = db;
            _me = me;
            _activity = activity;
        }

        public async Task<IActionResult> Index(StaffListViewModel filter)
        {
            var q = _db.Users.Include(u => u.PermissionOverrides).Where(u => u.Role == Roles.Administrator || u.Role == Roles.Staff);
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var t = $"%{filter.Search.Trim()}%";
                q = q.Where(u => EF.Functions.ILike(u.FullName, t) || EF.Functions.ILike(u.Email, t)
                                 || (u.JobTitle != null && EF.Functions.ILike(u.JobTitle, t))
                                 || (u.Department != null && EF.Functions.ILike(u.Department, t)));
            }
            if (filter.Role == Roles.Administrator || filter.Role == Roles.Staff) q = q.Where(u => u.Role == filter.Role);
            if (filter.Status == "active") q = q.Where(u => u.IsActive);
            if (filter.Status == "inactive") q = q.Where(u => !u.IsActive);

            filter.Rows = await q.OrderBy(u => u.Role).ThenBy(u => u.FullName).ToListAsync();
            return View(filter);
        }

        public IActionResult Create() => View("Form", new StaffFormViewModel());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(StaffFormViewModel model)
        {
            if (string.IsNullOrWhiteSpace(model.Password))
                ModelState.AddModelError(nameof(model.Password), "A password is required for a new account.");
            await Validate(model);
            if (!ModelState.IsValid) return View("Form", model);

            var u = new User { CreatedAt = DateTime.Now, AccountStatus = AccountStatus.Active };
            Copy(model, u);
            u.PasswordHash = _hasher.HashPassword(u, model.Password!);
            _db.Users.Add(u);
            await _db.SaveChangesAsync();
            await SaveOverrides(u.Id, model.Overrides);
            _activity.Log(_me.Id, "Staff account created", $"{u.FullName} ({u.Email}) created as {u.Role}.");
            await _db.SaveChangesAsync();

            TempData["Success"] = $"{u.FullName} can now sign in.";
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Edit(int id)
        {
            var u = await _db.Users.Include(x => x.PermissionOverrides).FirstOrDefaultAsync(x => x.Id == id && x.Role != Roles.Customer);
            if (u == null) return NotFound();
            return View("Form", new StaffFormViewModel
            {
                Id = u.Id, FullName = u.FullName, Email = u.Email, Phone = u.Phone, JobTitle = u.JobTitle,
                Department = u.Department, Role = u.Role, IsActive = u.IsActive,
                Overrides = u.PermissionOverrides.ToDictionary(p => p.Permission, p => p.Granted ? "grant" : "deny")
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, StaffFormViewModel model)
        {
            if (id != model.Id) return BadRequest();
            var u = await _db.Users.FirstOrDefaultAsync(x => x.Id == id && x.Role != Roles.Customer);
            if (u == null) return NotFound();

            // Nobody changes their own role, status or permissions
            if (u.Id == _me.Id && (model.Role != u.Role || !model.IsActive || model.Overrides.Any(o => o.Value is "grant" or "deny")))
                ModelState.AddModelError(string.Empty, "You cannot change your own role, status or permissions. Ask another administrator.");
            await Validate(model);
            if (!ModelState.IsValid) return View("Form", model);

            var wasActive = u.IsActive;
            Copy(model, u);
            if (!string.IsNullOrWhiteSpace(model.Password)) u.PasswordHash = _hasher.HashPassword(u, model.Password);
            if (u.Id != _me.Id) await SaveOverrides(u.Id, model.Overrides);
            if (wasActive != u.IsActive)
                _activity.Log(_me.Id, u.IsActive ? "Staff account activated" : "Staff account deactivated", $"{u.FullName} ({u.Email}).");
            _activity.Log(_me.Id, "Staff account updated", $"{u.FullName} ({u.Email}) — {u.Role}.");
            await _db.SaveChangesAsync();

            TempData["Success"] = $"{u.FullName} updated.";
            return RedirectToAction(nameof(Index));
        }

        // Quick activate / deactivate from the list
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Toggle(int id)
        {
            var u = await _db.Users.FirstOrDefaultAsync(x => x.Id == id && x.Role != Roles.Customer);
            if (u == null) return NotFound();
            if (u.Id == _me.Id)
            {
                TempData["Error"] = "You cannot deactivate your own account.";
                return RedirectToAction(nameof(Index));
            }
            u.IsActive = !u.IsActive;
            u.UpdatedAt = DateTime.Now;
            _activity.Log(_me.Id, u.IsActive ? "Staff account activated" : "Staff account deactivated", $"{u.FullName} ({u.Email}).");
            await _db.SaveChangesAsync();
            TempData["Success"] = $"{u.FullName} {(u.IsActive ? "activated" : "deactivated")}.";
            return RedirectToAction(nameof(Index));
        }

        private async Task Validate(StaffFormViewModel m)
        {
            if (m.Role != Roles.Administrator && m.Role != Roles.Staff)
                ModelState.AddModelError(nameof(m.Role), "Choose Administrator or Staff.");
            if (!string.IsNullOrWhiteSpace(m.Email))
            {
                var email = m.Email.Trim().ToLower();
                if (await _db.Users.AnyAsync(u => u.Email == email && u.Id != m.Id))
                    ModelState.AddModelError(nameof(m.Email), "An account with this email already exists.");
            }
        }

        private static void Copy(StaffFormViewModel m, User u)
        {
            u.FullName = m.FullName!.Trim();
            u.Email = m.Email!.Trim().ToLower();
            u.Phone = string.IsNullOrWhiteSpace(m.Phone) ? null : m.Phone.Trim();
            u.JobTitle = m.JobTitle!.Trim();
            u.Department = string.IsNullOrWhiteSpace(m.Department) ? null : m.Department.Trim();
            u.Role = m.Role!;
            u.IsActive = m.IsActive;
            u.UpdatedAt = DateTime.Now;
        }

        private async Task SaveOverrides(int userId, Dictionary<string, string> overrides)
        {
            _db.UserPermissions.RemoveRange(await _db.UserPermissions.Where(p => p.UserId == userId).ToListAsync());
            var valid = Permissions.All.Select(p => p.Key).Where(k => k != Permissions.BookTickets).ToHashSet();
            foreach (var (perm, value) in overrides)
            {
                if (!valid.Contains(perm) || (value != "grant" && value != "deny")) continue;
                _db.UserPermissions.Add(new UserPermission { UserId = userId, Permission = perm, Granted = value == "grant" });
            }
        }
    }
}

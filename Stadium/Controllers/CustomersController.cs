using System.Security.Cryptography;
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
    // FR 6.5 Customer management (staff and administrators)
    [Authorize, RequirePermission(Permissions.ManageCustomers)]
    public class CustomersController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly ActivityLogger _activity;
        private readonly PasswordHasher<User> _hasher = new();

        public CustomersController(AppDbContext db, CurrentUser me, ActivityLogger activity)
        {
            _db = db;
            _me = me;
            _activity = activity;
        }

        public async Task<IActionResult> Index(CustomerListViewModel filter)
        {
            var q = _db.Users.Where(u => u.Role == Roles.Customer);
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var t = $"%{filter.Search.Trim()}%";
                q = q.Where(u => EF.Functions.ILike(u.FullName, t) || EF.Functions.ILike(u.Email, t) || (u.Phone != null && EF.Functions.ILike(u.Phone, t)));
            }
            if (filter.Status == "active") q = q.Where(u => u.IsActive);
            if (filter.Status == "inactive") q = q.Where(u => !u.IsActive);

            filter.Rows = await q.OrderBy(u => u.FullName).Select(u => new CustomerRow
            {
                User = u,
                BookingCount = u.Bookings.Count(),
                Paid = u.Bookings.Where(b => b.Status == BookingStatus.Paid).Sum(b => (decimal?)b.Total) ?? 0
            }).ToListAsync();
            return View(filter);
        }

        public async Task<IActionResult> Details(int id)
        {
            var c = await _db.Users.FirstOrDefaultAsync(u => u.Id == id && u.Role == Roles.Customer);
            if (c == null) return NotFound();
            return View(new CustomerDetailsViewModel
            {
                Customer = c,
                Bookings = await _db.Bookings.Include(b => b.Event).Include(b => b.TicketCategory)
                    .Where(b => b.CustomerId == id).OrderByDescending(b => b.CreatedAt).ToListAsync()
            });
        }

        public IActionResult Create(string? returnUrl) => View("Form", new CustomerFormViewModel { ReturnUrl = returnUrl });

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CustomerFormViewModel model)
        {
            await Validate(model);
            if (!ModelState.IsValid) return View("Form", model);

            // Registered at the counter: a temporary password is generated; the customer can change it later
            var tempPassword = "Tmp-" + RandomNumberGenerator.GetInt32(100000, 999999);
            var c = new User
            {
                FullName = model.FullName!.Trim(), Email = model.Email!.Trim().ToLower(), Phone = model.Phone!.Trim(),
                Role = Roles.Customer, IsActive = true, AccountStatus = AccountStatus.Active,
                CreatedAt = DateTime.Now, UpdatedAt = DateTime.Now
            };
            c.PasswordHash = _hasher.HashPassword(c, tempPassword);
            _db.Users.Add(c);
            await _db.SaveChangesAsync();
            _activity.Log(_me.Id, "Customer registered", $"{c.FullName} ({c.Email}) registered by {_me.User!.FullName}.");
            await _db.SaveChangesAsync();

            TempData["Success"] = $"{c.FullName} registered. Temporary password for the customer: {tempPassword}";
            if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
                return Redirect(model.ReturnUrl + (model.ReturnUrl.Contains('?') ? "&" : "?") + "customerId=" + c.Id);
            return RedirectToAction(nameof(Details), new { id = c.Id });
        }

        public async Task<IActionResult> Edit(int id)
        {
            var c = await _db.Users.FirstOrDefaultAsync(u => u.Id == id && u.Role == Roles.Customer);
            if (c == null) return NotFound();
            return View("Form", new CustomerFormViewModel { Id = c.Id, FullName = c.FullName, Email = c.Email, Phone = c.Phone, IsActive = c.IsActive });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, CustomerFormViewModel model)
        {
            if (id != model.Id) return BadRequest();
            var c = await _db.Users.FirstOrDefaultAsync(u => u.Id == id && u.Role == Roles.Customer);
            if (c == null) return NotFound();
            await Validate(model);
            if (!ModelState.IsValid) return View("Form", model);

            c.FullName = model.FullName!.Trim();
            c.Email = model.Email!.Trim().ToLower();
            c.Phone = model.Phone!.Trim();
            if (c.IsActive != model.IsActive)
                _activity.Log(_me.Id, model.IsActive ? "Customer activated" : "Customer deactivated", $"{c.Email}.");
            c.IsActive = model.IsActive;
            c.UpdatedAt = DateTime.Now;
            _activity.Log(_me.Id, "Customer updated", $"{c.FullName} ({c.Email}) updated.");
            await _db.SaveChangesAsync();

            TempData["Success"] = $"{c.FullName} updated.";
            return RedirectToAction(nameof(Details), new { id });
        }

        private async Task Validate(CustomerFormViewModel m)
        {
            if (string.IsNullOrWhiteSpace(m.Email)) return;
            var email = m.Email.Trim().ToLower();
            if (await _db.Users.AnyAsync(u => u.Email == email && u.Id != m.Id))
                ModelState.AddModelError(nameof(m.Email), "An account with this email already exists.");
        }
    }
}

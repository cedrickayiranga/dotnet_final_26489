using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stadium.Data;
using Stadium.Models;
using Stadium.Models.ViewModels;
using Stadium.Services;

namespace Stadium.Controllers
{
    // Settings (administrator): General · Booking rules · Appearance · Security · Email · System · Support · Roles
    [Authorize, RequirePermission(Permissions.ManageSettings)]
    public class AppManagementController : Controller
    {
        public static readonly string[] Tabs = { "general", "booking", "appearance", "security", "email", "system", "support", "roles" };

        private static readonly Dictionary<string, string[]> TabKeys = new()
        {
            ["general"] = new[] { "StadiumName", "DefaultVenue", "Tagline", "Currency" },
            ["booking"] = new[] { "BookingExpiryHours", "CancelDeadlineHours", "MaxTicketsPerBooking", "AllowDemoPayment" },
            ["appearance"] = new[] { "AccentColor", "Density" },
            ["security"] = new[] { "MinPasswordLength", "SessionHours", "LockoutAttempts", "AllowRegistration", "RequireEmailVerification" },
            ["email"] = new[] { "SmtpEnabled", "SmtpHost", "SmtpPort", "SmtpUser", "SmtpPassword", "SmtpFrom" },
            ["system"] = new[] { "MaintenanceMode" },
            ["support"] = new[] { "SupportEmail", "SupportPhone", "SupportPhone2" }
        };
        private static readonly string[] BoolKeys = { "AllowDemoPayment", "AllowRegistration", "RequireEmailVerification", "SmtpEnabled", "MaintenanceMode" };
        private static readonly Dictionary<string, (int Min, int Max, string Label)> NumberKeys = new()
        {
            ["BookingExpiryHours"] = (1, 720, "Booking expiry (hours)"),
            ["CancelDeadlineHours"] = (0, 720, "Cancellation deadline (hours)"),
            ["MaxTicketsPerBooking"] = (1, 100, "Maximum tickets per booking"),
            ["MinPasswordLength"] = (6, 32, "Minimum password length"),
            ["SessionHours"] = (1, 72, "Session length"),
            ["LockoutAttempts"] = (3, 20, "Lockout attempts"),
            ["SmtpPort"] = (1, 65535, "SMTP port")
        };

        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly SettingsService _settings;
        private readonly IEmailSender _email;
        private readonly ActivityLogger _activity;
        private readonly FileStorage _files;
        private readonly IWebHostEnvironment _env;

        public AppManagementController(AppDbContext db, CurrentUser me, SettingsService settings, IEmailSender email,
            ActivityLogger activity, FileStorage files, IWebHostEnvironment env)
        {
            _db = db;
            _me = me;
            _settings = settings;
            _email = email;
            _activity = activity;
            _files = files;
            _env = env;
        }

        public async Task<IActionResult> Index(string? tab)
        {
            var vm = new AppManagementViewModel { Tab = Tabs.Contains(tab) ? tab! : "general", Settings = _settings.All() };
            if (vm.Tab == "system")
            {
                vm.SystemInfo = new Dictionary<string, string>
                {
                    ["Application"] = "Stadium Management System",
                    ["Schema"] = $"{AppDbContext.Schema} (version {DbInitializer.SchemaVersion})",
                    ["Database"] = "PostgreSQL · " + _db.Database.GetDbConnection().Database,
                    [".NET runtime"] = Environment.Version.ToString(),
                    ["Environment"] = _env.EnvironmentName,
                    ["Server time"] = DateTime.Now.ToString("dd MMM yyyy HH:mm"),
                    ["Events"] = (await _db.Events.CountAsync()).ToString(),
                    ["Bookings"] = (await _db.Bookings.CountAsync()).ToString(),
                    ["Customers"] = (await _db.Users.CountAsync(u => u.Role == Roles.Customer)).ToString(),
                    ["Staff accounts"] = (await _db.Users.CountAsync(u => u.Role != Roles.Customer)).ToString()
                };
            }
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveSettings(string tab, Dictionary<string, string?> settings)
        {
            if (!TabKeys.TryGetValue(tab, out var keys)) return BadRequest();

            foreach (var key in keys.Where(NumberKeys.ContainsKey))
            {
                var (min, max, label) = NumberKeys[key];
                if (!int.TryParse(settings.GetValueOrDefault(key), out var n) || n < min || n > max)
                    return Fail(tab, $"{label} must be a whole number between {min} and {max}.");
            }
            if (tab == "appearance" && !System.Text.RegularExpressions.Regex.IsMatch(settings.GetValueOrDefault("AccentColor") ?? "", "^#[0-9a-fA-F]{6}$"))
                return Fail(tab, "The colour must look like #0b7a6e.");
            if (tab == "general" && string.IsNullOrWhiteSpace(settings.GetValueOrDefault("StadiumName")))
                return Fail(tab, "The stadium name is required.");

            foreach (var key in keys)
            {
                if (BoolKeys.Contains(key))
                    await _settings.SetAsync(key, settings.GetValueOrDefault(key) == "true" ? "true" : "false");
                else if (key == "SmtpPassword" && string.IsNullOrEmpty(settings.GetValueOrDefault(key)))
                    continue;   // empty = keep the saved password
                else if (settings.TryGetValue(key, out var v))
                    await _settings.SetAsync(key, v?.Trim());
            }
            _activity.Log(_me.Id, "Settings saved", $"Settings → {tab} updated.");
            await _db.SaveChangesAsync();
            TempData["Success"] = "Settings saved.";
            return RedirectToAction(nameof(Index), new { tab });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadImage(string slot, IFormFile? image)
        {
            var key = slot switch { "hero" => "HeroImage", "logo" => "LogoImage", _ => null };
            if (key == null) return BadRequest();
            var tab = slot == "logo" ? "appearance" : "general";
            if (image == null) return Fail(tab, "Choose an image first.");
            var error = _files.ValidateImage(image);
            if (error != null) return Fail(tab, error);

            _files.DeleteBranding(_settings.Get(key));
            await _settings.SetAsync(key, await _files.SaveBrandingAsync(image, slot));
            _activity.Log(_me.Id, "Branding updated", $"{key} replaced.");
            await _db.SaveChangesAsync();
            TempData["Success"] = "Image updated.";
            return RedirectToAction(nameof(Index), new { tab });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveImage(string slot)
        {
            var key = slot switch { "hero" => "HeroImage", "logo" => "LogoImage", _ => null };
            if (key == null) return BadRequest();
            _files.DeleteBranding(_settings.Get(key));
            await _settings.SetAsync(key, "");
            await _db.SaveChangesAsync();
            TempData["Success"] = "Image removed.";
            return RedirectToAction(nameof(Index), new { tab = slot == "logo" ? "appearance" : "general" });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SendTestEmail(string? to)
        {
            var target = string.IsNullOrWhiteSpace(to) ? _me.User!.Email : to.Trim();
            var error = await _email.SendNowAsync(target, "Stadium test email", "This is a test email. Email sending works.");
            if (error != null) return Fail("email", "Test email failed: " + error);
            TempData["Success"] = $"Test email sent to {target}.";
            return RedirectToAction(nameof(Index), new { tab = "email" });
        }

        private IActionResult Fail(string tab, string message)
        {
            TempData["Error"] = message;
            return RedirectToAction(nameof(Index), new { tab });
        }
    }
}

using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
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
    // FR 6.1: sign in (lockout + optional email code), customer registration (+ optional email verification),
    // sign out, profile and password.
    public class AccountController : Controller
    {
        private readonly AppDbContext _db;
        private readonly SettingsService _settings;
        private readonly IEmailSender _email;
        private readonly ActivityLogger _activity;
        private readonly CurrentUser _me;
        private readonly IWebHostEnvironment _env;
        private readonly PasswordHasher<User> _hasher = new();

        public AccountController(AppDbContext db, SettingsService settings, IEmailSender email,
            ActivityLogger activity, CurrentUser me, IWebHostEnvironment env)
        {
            _db = db;
            _settings = settings;
            _email = email;
            _activity = activity;
            _me = me;
            _env = env;
        }

        // ===================== SIGN IN =====================
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Dashboard", "Home");
            ViewData["ReturnUrl"] = returnUrl;
            return View(new LoginViewModel());
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            if (!ModelState.IsValid) return View(model);

            var email = model.Email!.Trim().ToLower();
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);

            if (user != null && user.LockoutUntil > DateTime.Now)
            {
                var minutes = (int)Math.Ceiling((user.LockoutUntil.Value - DateTime.Now).TotalMinutes);
                ModelState.AddModelError(string.Empty, $"Too many failed attempts. Try again in {minutes} minute(s).");
                return View(model);
            }

            // Same message for unknown email and wrong password (no security details exposed)
            if (user == null || _hasher.VerifyHashedPassword(user, user.PasswordHash, model.Password!) == PasswordVerificationResult.Failed)
            {
                if (user != null)
                {
                    user.FailedLogins++;
                    var limit = _settings.GetInt("LockoutAttempts", 5);
                    if (user.FailedLogins >= limit)
                    {
                        user.LockoutUntil = DateTime.Now.AddMinutes(15);
                        user.FailedLogins = 0;
                        _activity.Log(user.Id, "Account locked", $"{user.Email} locked for 15 minutes after {limit} failed sign-ins.");
                    }
                    await _db.SaveChangesAsync();
                }
                ModelState.AddModelError(string.Empty, "Invalid email or password.");
                return View(model);
            }

            if (!user.IsActive)
            {
                ModelState.AddModelError(string.Empty, "This account is deactivated. Please contact the stadium office.");
                return View(model);
            }

            user.FailedLogins = 0;
            user.LockoutUntil = null;
            await _db.SaveChangesAsync();

            if (user.AccountStatus == AccountStatus.PendingEmailVerification)
                return RedirectToAction(nameof(VerifyEmail), new { email = user.Email });

            if (user.MfaEnabled)
            {
                user.MfaCode = NewCode();
                user.MfaCodeExpires = DateTime.Now.AddMinutes(10);
                await _db.SaveChangesAsync();
                await _email.SendNowAsync(user.Email, "Your sign-in code", $"Your sign-in code is {user.MfaCode}. It expires in 10 minutes.");
                TempData["MfaEmail"] = user.Email;
                TempData["MfaRemember"] = model.RememberMe;
                TempData["ReturnUrl"] = returnUrl;
                return RedirectToAction(nameof(Mfa));
            }

            return await CompleteSignIn(user, model.RememberMe, returnUrl);
        }

        [HttpGet]
        public async Task<IActionResult> Mfa()
        {
            if (TempData.Peek("MfaEmail") is not string email) return RedirectToAction(nameof(Login));
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);
            return View(new CodeViewModel { Email = email, DevCode = DevCode(user?.MfaCode) });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Mfa(CodeViewModel model)
        {
            if (TempData.Peek("MfaEmail") is not string email) return RedirectToAction(nameof(Login));
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);
            if (user == null) return RedirectToAction(nameof(Login));

            if (ModelState.IsValid && (user.MfaCode != model.Code || user.MfaCodeExpires < DateTime.Now))
                ModelState.AddModelError(nameof(model.Code), "The code is wrong or has expired.");
            if (!ModelState.IsValid)
            {
                model.Email = email;
                model.DevCode = DevCode(user.MfaCode);
                return View(model);
            }

            user.MfaCode = null;
            user.MfaCodeExpires = null;
            await _db.SaveChangesAsync();
            var remember = TempData["MfaRemember"] as bool? ?? false;
            var returnUrl = TempData["ReturnUrl"] as string;
            TempData.Remove("MfaEmail");
            return await CompleteSignIn(user, remember, returnUrl);
        }

        private async Task<IActionResult> CompleteSignIn(User user, bool remember, string? returnUrl)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.FullName),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Role, user.Role)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
                new AuthenticationProperties
                {
                    IsPersistent = remember,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddHours(_settings.GetInt("SessionHours", 8))
                });

            user.LastLoginAt = DateTime.Now;
            await _db.SaveChangesAsync();

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
            return RedirectToAction("Dashboard", "Home");
        }

        // ===================== CUSTOMER REGISTRATION =====================
        [HttpGet]
        public IActionResult Register(string? returnUrl = null)
        {
            if (!_settings.GetBool("AllowRegistration")) return View("RegistrationClosed");
            ViewData["MinPassword"] = _settings.GetInt("MinPasswordLength", 8);
            ViewData["ReturnUrl"] = returnUrl;
            return View(new RegisterViewModel());
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model, string? returnUrl = null)
        {
            if (!_settings.GetBool("AllowRegistration")) return View("RegistrationClosed");
            var min = _settings.GetInt("MinPasswordLength", 8);
            ViewData["MinPassword"] = min;
            ViewData["ReturnUrl"] = returnUrl;

            if (!string.IsNullOrEmpty(model.Password) && model.Password.Length < min)
                ModelState.AddModelError(nameof(model.Password), $"Password must be at least {min} characters.");
            var email = model.Email?.Trim().ToLower() ?? "";
            if (email.Length > 0 && await _db.Users.AnyAsync(u => u.Email == email))
                ModelState.AddModelError(nameof(model.Email), "An account with this email already exists. Sign in instead.");
            if (!ModelState.IsValid) return View(model);

            var verify = _settings.GetBool("RequireEmailVerification");
            var user = new User
            {
                FullName = model.FullName!.Trim(),
                Email = email,
                Phone = model.Phone!.Trim(),
                Role = Roles.Customer,
                AccountStatus = verify ? AccountStatus.PendingEmailVerification : AccountStatus.Active,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now
            };
            user.PasswordHash = _hasher.HashPassword(user, model.Password!);
            if (verify)
            {
                user.EmailCode = NewCode();
                user.EmailCodeExpires = DateTime.Now.AddHours(24);
            }
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            _activity.Log(user.Id, "Customer registered", $"{user.FullName} ({user.Email}) created an account.");
            await _db.SaveChangesAsync();

            if (verify)
            {
                await _email.SendNowAsync(user.Email, "Verify your account", $"Your verification code is {user.EmailCode}.");
                TempData["ReturnUrl"] = returnUrl;
                return RedirectToAction(nameof(VerifyEmail), new { email = user.Email });
            }

            TempData["Success"] = "Welcome! Your account is ready.";
            return await CompleteSignIn(user, false, returnUrl);
        }

        [HttpGet]
        public async Task<IActionResult> VerifyEmail(string? email)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == (email ?? "").ToLower());
            if (user == null || user.AccountStatus != AccountStatus.PendingEmailVerification) return RedirectToAction(nameof(Login));
            return View(new CodeViewModel { Email = user.Email, DevCode = DevCode(user.EmailCode) });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyEmail(CodeViewModel model)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == (model.Email ?? "").ToLower());
            if (user == null || user.AccountStatus != AccountStatus.PendingEmailVerification) return RedirectToAction(nameof(Login));

            if (ModelState.IsValid && (user.EmailCode != model.Code || user.EmailCodeExpires < DateTime.Now))
                ModelState.AddModelError(nameof(model.Code), "The code is wrong or has expired. Request a new one.");
            if (!ModelState.IsValid)
            {
                model.DevCode = DevCode(user.EmailCode);
                return View(model);
            }

            user.AccountStatus = AccountStatus.Active;
            user.EmailCode = null;
            user.EmailCodeExpires = null;
            await _db.SaveChangesAsync();
            TempData["Success"] = "Email verified. Welcome!";
            return await CompleteSignIn(user, false, TempData["ReturnUrl"] as string);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendCode(string? email)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == (email ?? "").ToLower());
            if (user != null && user.AccountStatus == AccountStatus.PendingEmailVerification)
            {
                user.EmailCode = NewCode();
                user.EmailCodeExpires = DateTime.Now.AddHours(24);
                await _db.SaveChangesAsync();
                await _email.SendNowAsync(user.Email, "Verify your account", $"Your verification code is {user.EmailCode}.");
                TempData["Success"] = "A new code has been sent.";
            }
            return RedirectToAction(nameof(VerifyEmail), new { email });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            TempData["Success"] = "You have been signed out.";
            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        public IActionResult AccessDenied() => View();

        // ===================== PROFILE / PASSWORD =====================
        [Authorize, HttpGet]
        public async Task<IActionResult> Settings()
        {
            var user = await _db.Users.FindAsync(_me.Id);
            if (user == null) return RedirectToAction(nameof(Login));
            return View(Build(user));
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile([Bind(Prefix = "Profile")] ProfileViewModel model)
        {
            var user = await _db.Users.FindAsync(_me.Id);
            if (user == null) return RedirectToAction(nameof(Login));
            if (!ModelState.IsValid)
            {
                var vm = Build(user);
                vm.Profile = model;
                return View("Settings", vm);
            }
            user.FullName = model.FullName!.Trim();
            user.Phone = string.IsNullOrWhiteSpace(model.Phone) ? null : model.Phone.Trim();
            user.UpdatedAt = DateTime.Now;
            await _db.SaveChangesAsync();
            TempData["Success"] = "Profile updated.";
            return RedirectToAction(nameof(Settings));
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword([Bind(Prefix = "Password")] ChangePasswordViewModel model)
        {
            var user = await _db.Users.FindAsync(_me.Id);
            if (user == null) return RedirectToAction(nameof(Login));
            if (!_me.Has(Permissions.ChangePassword)) return Forbid();

            var min = _settings.GetInt("MinPasswordLength", 8);
            if (!string.IsNullOrEmpty(model.NewPassword) && model.NewPassword.Length < min)
                ModelState.AddModelError("Password.NewPassword", $"Password must be at least {min} characters.");
            if (ModelState.IsValid && _hasher.VerifyHashedPassword(user, user.PasswordHash, model.CurrentPassword!) == PasswordVerificationResult.Failed)
                ModelState.AddModelError("Password.CurrentPassword", "The current password is not correct.");
            if (!ModelState.IsValid) return View("Settings", Build(user));

            user.PasswordHash = _hasher.HashPassword(user, model.NewPassword!);
            user.UpdatedAt = DateTime.Now;
            _activity.Log(user.Id, "Password changed", $"{user.Email} changed their password.");
            await _db.SaveChangesAsync();
            TempData["Success"] = "Password changed.";
            return RedirectToAction(nameof(Settings));
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdatePreferences(string? language, bool mfaEnabled)
        {
            var user = await _db.Users.FindAsync(_me.Id);
            if (user == null) return RedirectToAction(nameof(Login));
            user.Language = language is "en" or "rw" or "fr" ? language : "en";
            user.MfaEnabled = mfaEnabled;
            await _db.SaveChangesAsync();
            TempData["Success"] = "Preferences saved.";
            return RedirectToAction(nameof(Settings));
        }

        private SettingsPageViewModel Build(User user) => new()
        {
            User = user,
            Profile = new ProfileViewModel { FullName = user.FullName, Phone = user.Phone },
            MinPasswordLength = _settings.GetInt("MinPasswordLength", 8)
        };

        private static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

        private string? DevCode(string? code) => _env.IsDevelopment() && !_settings.GetBool("SmtpEnabled") ? code : null;
    }
}

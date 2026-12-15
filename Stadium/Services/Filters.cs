using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Stadium.Data;
using Stadium.Models;

namespace Stadium.Services
{
    // [RequirePermission(Permissions.ManageEvents)] — checks the user's permissions on every request.
    // Hiding a menu item is not enough: typing the URL is blocked here too.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class RequirePermissionAttribute : Attribute, IAuthorizationFilter
    {
        private readonly string[] _anyOf;

        public RequirePermissionAttribute(params string[] anyOf)
        {
            _anyOf = anyOf;
        }

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            if (context.HttpContext.User.Identity?.IsAuthenticated != true)
            {
                context.Result = new ChallengeResult();
                return;
            }
            var me = context.HttpContext.RequestServices.GetRequiredService<CurrentUser>();
            if (!_anyOf.Any(me.Has))
                context.Result = new ForbidResult();
        }
    }

    // Runs before every action:
    //  - signs out deleted or deactivated accounts
    //  - maintenance mode (only administrators can work)
    //  - housekeeping: expire unpaid bookings, complete finished events
    public class AccountGateFilter : IAsyncActionFilter
    {
        private readonly CurrentUser _me;
        private readonly SettingsService _settings;
        private readonly AppDbContext _db;

        public AccountGateFilter(CurrentUser me, SettingsService settings, AppDbContext db)
        {
            _me = me;
            _settings = settings;
            _db = db;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            await BookingRules.HousekeepingAsync(_db);

            var controller = context.RouteData.Values["controller"]?.ToString() ?? "";
            var action = context.RouteData.Values["action"]?.ToString() ?? "";
            var http = context.HttpContext;
            var isMaintenancePage = controller == "Home" && action == "Maintenance";

            if (http.User.Identity?.IsAuthenticated == true)
            {
                var user = _me.User;
                if (user == null || !user.IsActive)
                {
                    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    context.Result = new RedirectToActionResult("Login", "Account", null);
                    return;
                }
                if (_settings.GetBool("MaintenanceMode") && !_me.Has(Permissions.ManageSettings)
                    && !isMaintenancePage && controller != "Account")
                {
                    context.Result = new RedirectToActionResult("Maintenance", "Home", null);
                    return;
                }
            }
            else if (_settings.GetBool("MaintenanceMode") && controller != "Account" && !isMaintenancePage)
            {
                context.Result = new RedirectToActionResult("Maintenance", "Home", null);
                return;
            }

            await next();
        }
    }
}

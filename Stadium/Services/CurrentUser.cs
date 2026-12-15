using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Stadium.Data;
using Stadium.Models;

namespace Stadium.Services
{
    // The signed-in user + effective permissions (role defaults + per-user grants - per-user denies).
    // Loaded from the database once per request, so changes (e.g. deactivation) apply immediately.
    public class CurrentUser
    {
        private readonly AppDbContext _db;
        private readonly IHttpContextAccessor _http;
        private bool _loaded;
        private User? _user;
        private HashSet<string> _permissions = new();

        public CurrentUser(AppDbContext db, IHttpContextAccessor http)
        {
            _db = db;
            _http = http;
        }

        public User? User { get { Load(); return _user; } }
        public int Id => User?.Id ?? 0;
        public string Role => User?.Role ?? string.Empty;
        public bool IsCustomer => Role == Roles.Customer;
        public bool IsInternal => Role == Roles.Administrator || Role == Roles.Staff;

        public bool Has(string permission)
        {
            Load();
            return _permissions.Contains(permission);
        }

        private void Load()
        {
            if (_loaded) return;
            _loaded = true;
            var idText = _http.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!int.TryParse(idText, out var id)) return;

            _user = _db.Users.Include(u => u.PermissionOverrides).AsNoTracking().FirstOrDefault(u => u.Id == id);
            if (_user != null) _permissions = Effective(_user);
        }

        // user.PermissionOverrides must be loaded
        public static HashSet<string> Effective(User user)
        {
            var set = new HashSet<string>(Permissions.RoleDefaults.TryGetValue(user.Role, out var defaults) ? defaults : Array.Empty<string>());
            foreach (var o in user.PermissionOverrides)
            {
                if (o.Granted) set.Add(o.Permission);
                else set.Remove(o.Permission);
            }
            return set;
        }
    }
}

using System.ComponentModel.DataAnnotations;

namespace Stadium.Models
{
    // Table: Users — administrators, staff and customers
    public class User
    {
        public int Id { get; set; }

        [Required, StringLength(100)]
        [Display(Name = "Full name")]
        public string FullName { get; set; } = string.Empty;

        [Required, EmailAddress, StringLength(150)]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string PasswordHash { get; set; } = string.Empty;

        [Required, StringLength(20)]
        public string Role { get; set; } = Roles.Customer;

        [StringLength(20)]
        [Display(Name = "Phone number")]
        public string? Phone { get; set; }

        // Staff only
        [StringLength(80)] [Display(Name = "Job title")] public string? JobTitle { get; set; }
        [StringLength(80)] public string? Department { get; set; }

        public AccountStatus AccountStatus { get; set; } = AccountStatus.Active;

        // false = deactivated: cannot sign in
        public bool IsActive { get; set; } = true;

        // Email verification + two-step sign in (6-digit codes)
        [StringLength(10)] public string? EmailCode { get; set; }
        public DateTime? EmailCodeExpires { get; set; }
        public bool MfaEnabled { get; set; }
        [StringLength(10)] public string? MfaCode { get; set; }
        public DateTime? MfaCodeExpires { get; set; }

        // Lockout after repeated wrong passwords
        public int FailedLogins { get; set; }
        public DateTime? LockoutUntil { get; set; }

        [StringLength(5)] public string Language { get; set; } = "en";

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
        public DateTime? LastLoginAt { get; set; }

        public ICollection<Booking> Bookings { get; set; } = new List<Booking>();
        public ICollection<UserPermission> PermissionOverrides { get; set; } = new List<UserPermission>();
    }

    // Table: UserPermissions — extra (grant) or removed (deny) permissions for one user
    public class UserPermission
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }

        [Required, StringLength(50)]
        public string Permission { get; set; } = string.Empty;

        public bool Granted { get; set; }
    }
}

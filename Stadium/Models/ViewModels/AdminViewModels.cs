using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Stadium.Models.ViewModels
{
    // ===================== Customers =====================
    public class CustomerRow
    {
        public User User { get; set; } = null!;
        public int BookingCount { get; set; }
        public decimal Paid { get; set; }
    }

    public class CustomerListViewModel
    {
        public string? Search { get; set; }
        public string? Status { get; set; }   // active | inactive
        [BindNever] public List<CustomerRow> Rows { get; set; } = new();
    }

    public class CustomerDetailsViewModel
    {
        public User Customer { get; set; } = null!;
        public List<Booking> Bookings { get; set; } = new();
        public int TicketsPaid => Bookings.Where(b => b.Status == BookingStatus.Paid).Sum(b => b.Quantity);
        public decimal Paid => Bookings.Where(b => b.Status == BookingStatus.Paid).Sum(b => b.Total);
        public int Active => Bookings.Count(b => b.IsActive);
    }

    public class CustomerFormViewModel
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100)]
        [Display(Name = "Full name")]
        public string? FullName { get; set; }

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(150)]
        public string? Email { get; set; }

        [Required(ErrorMessage = "Phone number is required.")]
        [Phone(ErrorMessage = "Enter a valid phone number.")]
        [StringLength(20)]
        [Display(Name = "Phone number")]
        public string? Phone { get; set; }

        [Display(Name = "Account active")]
        public bool IsActive { get; set; } = true;

        // After creating, go back to the staff booking form
        public string? ReturnUrl { get; set; }
    }

    // ===================== Staff =====================
    public class StaffListViewModel
    {
        public string? Search { get; set; }
        public string? Role { get; set; }
        public string? Status { get; set; }   // active | inactive
        [BindNever] public List<User> Rows { get; set; } = new();
    }

    public class StaffFormViewModel
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100)]
        [Display(Name = "Full name")]
        public string? FullName { get; set; }

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(150)]
        public string? Email { get; set; }

        [Phone(ErrorMessage = "Enter a valid phone number.")]
        [StringLength(20)]
        [Display(Name = "Phone number")]
        public string? Phone { get; set; }

        [Required(ErrorMessage = "Job title is required.")]
        [StringLength(80)]
        [Display(Name = "Job title")]
        public string? JobTitle { get; set; }

        [StringLength(80)]
        public string? Department { get; set; }

        [Required(ErrorMessage = "Choose a role.")]
        public string? Role { get; set; } = Roles.Staff;

        [Display(Name = "Account active")]
        public bool IsActive { get; set; } = true;

        [StringLength(100, MinimumLength = 6, ErrorMessage = "Password must be at least 6 characters.")]
        [DataType(DataType.Password)]
        public string? Password { get; set; }

        [DataType(DataType.Password)]
        [Display(Name = "Confirm password")]
        [Compare("Password", ErrorMessage = "Passwords do not match.")]
        public string? ConfirmPassword { get; set; }

        // permission key -> "grant" | "deny" | "" (from role)
        public Dictionary<string, string> Overrides { get; set; } = new();
    }

    // ===================== Settings =====================
    public class AppManagementViewModel
    {
        public string Tab { get; set; } = "general";
        public Dictionary<string, string> Settings { get; set; } = new();
        public Dictionary<string, string> SystemInfo { get; set; } = new();

        public string S(string key, string fallback = "") =>
            Settings.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : fallback;
        public bool On(string key) => S(key) == "true";
    }
}

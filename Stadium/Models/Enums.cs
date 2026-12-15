using System.ComponentModel.DataAnnotations;

namespace Stadium.Models
{
    // Event life cycle: Draft -> Published -> Completed, or Cancelled
    public enum EventStatus
    {
        [Display(Name = "Draft")] Draft = 0,
        [Display(Name = "Published")] Published = 1,
        [Display(Name = "Cancelled")] Cancelled = 2,
        [Display(Name = "Completed")] Completed = 3
    }

    public enum EventType
    {
        [Display(Name = "Football")] Football = 0,
        [Display(Name = "Basketball")] Basketball = 1,
        [Display(Name = "Volleyball")] Volleyball = 2,
        [Display(Name = "Athletics")] Athletics = 3,
        [Display(Name = "Concert")] Concert = 4,
        [Display(Name = "Conference")] Conference = 5,
        [Display(Name = "Other")] Other = 6
    }

    // Booking life cycle: Pending Payment -> Paid, or Cancelled / Expired
    public enum BookingStatus
    {
        [Display(Name = "Pending Payment")] PendingPayment = 0,
        [Display(Name = "Paid")] Paid = 1,
        [Display(Name = "Cancelled")] Cancelled = 2,
        [Display(Name = "Expired")] Expired = 3
    }

    // How a payment was received (recorded by staff — no real payment gateway)
    public enum PaymentMethod
    {
        [Display(Name = "Cash")] Cash = 0,
        [Display(Name = "Mobile Money")] MobileMoney = 1,
        [Display(Name = "Card (at the office)")] Card = 2,
        [Display(Name = "Bank Transfer")] BankTransfer = 3,
        [Display(Name = "Demonstration payment")] Demo = 4
    }

    public enum BookingChannel
    {
        [Display(Name = "Online")] Online = 0,
        [Display(Name = "Ticket office")] Counter = 1
    }

    public enum AccountStatus
    {
        [Display(Name = "Pending email verification")] PendingEmailVerification = 0,
        [Display(Name = "Active")] Active = 1
    }

    // The three roles of the system
    public static class Roles
    {
        public const string Administrator = "Administrator";
        public const string Staff = "Staff";
        public const string Customer = "Customer";

        public static readonly string[] All = { Administrator, Staff, Customer };
        public static readonly string[] Internal = { Administrator, Staff };
    }

    // Every action is a permission; roles are fixed sets of permissions.
    // The administrator can give one staff member an extra permission (e.g. View reports).
    public static class Permissions
    {
        public const string ViewEvents = "ViewEvents";           // admin/staff portal
        public const string ManageEvents = "ManageEvents";       // create, edit, publish, cancel events
        public const string ManageBookings = "ManageBookings";   // record bookings, mark paid, cancel
        public const string ManageCustomers = "ManageCustomers";
        public const string ManageStaff = "ManageStaff";
        public const string ViewReports = "ViewReports";
        public const string ManageSettings = "ManageSettings";
        public const string ViewAuditLog = "ViewAuditLog";
        public const string BookTickets = "BookTickets";         // customer portal
        public const string ChangePassword = "ChangePassword";

        public static readonly (string Key, string Label, string Module)[] All =
        {
            (ViewEvents, "Open the staff portal and view events", "Operations"),
            (ManageEvents, "Create, edit, publish and cancel events", "Operations"),
            (ManageBookings, "Record bookings, mark paid, cancel bookings", "Operations"),
            (ManageCustomers, "Create and edit customer records", "Operations"),
            (ViewReports, "View reports and revenue", "Management"),
            (ViewAuditLog, "View the audit log", "Management"),
            (ManageStaff, "Manage staff accounts", "Administration"),
            (ManageSettings, "Manage system settings", "Administration"),
            (BookTickets, "Book tickets online", "Customer"),
            (ChangePassword, "Change own password", "Account")
        };

        public static string Label(string key) => All.FirstOrDefault(p => p.Key == key).Label ?? key;

        public static readonly Dictionary<string, string[]> RoleDefaults = new()
        {
            [Roles.Administrator] = new[] { ViewEvents, ManageEvents, ManageBookings, ManageCustomers, ViewReports, ViewAuditLog, ManageStaff, ManageSettings, ChangePassword },
            [Roles.Staff] = new[] { ViewEvents, ManageBookings, ManageCustomers, ChangePassword },
            [Roles.Customer] = new[] { BookTickets, ChangePassword }
        };
    }
}

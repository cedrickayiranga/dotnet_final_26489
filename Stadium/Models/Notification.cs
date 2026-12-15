using System.ComponentModel.DataAnnotations;

namespace Stadium.Models
{
    // Table: Notifications — in-app messages (and a copy of emails)
    public class Notification
    {
        public int Id { get; set; }

        public int UserId { get; set; }
        public User? User { get; set; }

        // Click-through targets
        public int? BookingId { get; set; }
        public int? EventId { get; set; }

        // booking | payment | cancelled | event | account
        [StringLength(20)]
        public string Type { get; set; } = "info";

        [Required, StringLength(200)]
        public string Subject { get; set; } = string.Empty;

        [Required, StringLength(2000)]
        public string Body { get; set; } = string.Empty;

        public bool EmailSent { get; set; }
        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }

    // Table: AppSettings — key/value settings edited in Settings
    public class AppSetting
    {
        [Key, StringLength(60)]
        public string Key { get; set; } = string.Empty;

        [StringLength(2000)]
        public string? Value { get; set; }
    }
}

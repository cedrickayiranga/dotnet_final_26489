using System.ComponentModel.DataAnnotations;

namespace Stadium.Models
{
    // Table: ActivityLogs — who changed what and when (audit trail)
    public class ActivityLog
    {
        public int Id { get; set; }

        public int? UserId { get; set; }
        public User? User { get; set; }

        public int? EventId { get; set; }
        public Event? Event { get; set; }

        public int? BookingId { get; set; }
        public Booking? Booking { get; set; }

        [Required, StringLength(100)]
        public string Action { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Details { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}

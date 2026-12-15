using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Stadium.Models
{
    // Table: Events — matches, concerts and other events at the stadium
    public class Event
    {
        public int Id { get; set; }

        [Required, StringLength(150)]
        public string Name { get; set; } = string.Empty;

        [StringLength(2000)]
        public string Description { get; set; } = string.Empty;

        public EventType Type { get; set; }

        [Display(Name = "Starts")]
        public DateTime StartAt { get; set; }

        [Display(Name = "Ends")]
        public DateTime? EndAt { get; set; }

        [Required, StringLength(150)]
        public string Venue { get; set; } = string.Empty;

        // Maximum number of tickets for this event
        public int Capacity { get; set; }

        public EventStatus Status { get; set; } = EventStatus.Draft;

        // Optional banner (stored in Controllers/Data/uploads/events)
        [StringLength(100)]
        public string? ImageFile { get; set; }

        [StringLength(300)]
        public string? CancelReason { get; set; }

        public int? CreatedById { get; set; }
        public User? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        public ICollection<TicketCategory> Categories { get; set; } = new List<TicketCategory>();
        public ICollection<Booking> Bookings { get; set; } = new List<Booking>();

        [NotMapped] public bool IsUpcoming => StartAt > DateTime.Now;
        [NotMapped] public int Allocated => Categories.Sum(c => c.Quantity);
    }

    // Table: TicketCategories — e.g. Standard, Premium, VIP for one event
    public class TicketCategory
    {
        public int Id { get; set; }

        public int EventId { get; set; }
        public Event? Event { get; set; }

        [Required, StringLength(50)]
        public string Name { get; set; } = string.Empty;

        [StringLength(200)]
        public string? Description { get; set; }

        [Column(TypeName = "numeric(18,2)")]
        public decimal Price { get; set; }

        // Tickets allocated to this category
        public int Quantity { get; set; }

        public int SortOrder { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        public ICollection<Booking> Bookings { get; set; } = new List<Booking>();
    }
}

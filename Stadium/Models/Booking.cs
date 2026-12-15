using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Stadium.Models
{
    // Table: Bookings — one customer, one event, one ticket category, a quantity
    public class Booking
    {
        public int Id { get; set; }

        // Unique, human-readable, e.g. BK-26-7K3QXM
        [Required, StringLength(20)]
        public string Reference { get; set; } = string.Empty;

        public int CustomerId { get; set; }
        public User? Customer { get; set; }

        public int EventId { get; set; }
        public Event? Event { get; set; }

        public int TicketCategoryId { get; set; }
        public TicketCategory? TicketCategory { get; set; }

        public int Quantity { get; set; }

        // Price at the moment of booking (later price changes do not change old bookings)
        [Column(TypeName = "numeric(18,2)")]
        public decimal UnitPrice { get; set; }

        // Always UnitPrice x Quantity — never typed by a user
        [Column(TypeName = "numeric(18,2)")]
        public decimal Total { get; set; }

        public BookingStatus Status { get; set; } = BookingStatus.PendingPayment;
        public BookingChannel Channel { get; set; } = BookingChannel.Online;

        // Payment recording (no real gateway)
        public PaymentMethod? PaymentMethod { get; set; }
        [StringLength(100)] public string? PaymentReference { get; set; }
        public DateTime? PaidAt { get; set; }
        public int? PaidById { get; set; }
        public User? PaidBy { get; set; }

        // Cancellation (never deleted — history is kept)
        public DateTime? CancelledAt { get; set; }
        public int? CancelledById { get; set; }
        public User? CancelledBy { get; set; }
        [StringLength(300)] public string? CancelReason { get; set; }

        // Unpaid bookings expire at this time
        public DateTime? ExpiresAt { get; set; }

        public int? CreatedById { get; set; }
        public User? CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        // Pending and Paid bookings hold tickets; Cancelled and Expired release them
        [NotMapped] public bool IsActive => Status == BookingStatus.PendingPayment || Status == BookingStatus.Paid;
    }
}

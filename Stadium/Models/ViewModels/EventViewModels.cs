using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Stadium.Models.ViewModels
{
    // ===================== Shared =====================
    public class ChartSlice
    {
        public string Label { get; set; } = string.Empty;
        public int Value { get; set; }
        public decimal Amount { get; set; }
        public string Tone { get; set; } = "accent";
    }

    public class StatCardModel
    {
        public string Label { get; set; } = string.Empty;
        public string Value { get; set; } = "0";
        public string Icon { get; set; } = "circle";
        public string Tone { get; set; } = "accent";
        public string? Hint { get; set; }
        public string? Href { get; set; }
        public bool Active { get; set; }
    }

    // Inventory of one ticket category
    public class CategoryStat
    {
        public TicketCategory Category { get; set; } = null!;
        public int Held { get; set; }       // pending + paid
        public int Sold { get; set; }       // paid
        public int Remaining => Math.Max(0, Category.Quantity - Held);
    }

    // One event with its inventory totals
    public class EventRow
    {
        public Event Event { get; set; } = null!;
        public int Allocated { get; set; }
        public int Held { get; set; }
        public int Sold { get; set; }
        public decimal Revenue { get; set; }
        public decimal? MinPrice { get; set; }
        public int Remaining => Math.Max(0, Allocated - Held);
        public int FillPercent => Event.Capacity <= 0 ? 0 : (int)Math.Round(Held * 100.0 / Event.Capacity);
    }

    // ===================== Events =====================

    // Create / edit form, grouped like the spec: Information · Schedule & Location · Capacity & Ticketing · Publication
    public class EventFormViewModel
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Event name is required.")]
        [StringLength(150, MinimumLength = 3, ErrorMessage = "Name must be 3–150 characters.")]
        [Display(Name = "Event name")]
        public string? Name { get; set; }

        [Required(ErrorMessage = "Description is required.")]
        [StringLength(2000, MinimumLength = 10, ErrorMessage = "Description must be 10–2000 characters.")]
        public string? Description { get; set; }

        [Required(ErrorMessage = "Event type is required.")]
        [Display(Name = "Event type")]
        public EventType? Type { get; set; }

        [Required(ErrorMessage = "Date is required.")]
        [DataType(DataType.Date)]
        public DateTime? Date { get; set; }

        [Required(ErrorMessage = "Start time is required.")]
        [DataType(DataType.Time)]
        [Display(Name = "Start time")]
        public TimeSpan? StartTime { get; set; }

        [DataType(DataType.Time)]
        [Display(Name = "End time")]
        public TimeSpan? EndTime { get; set; }

        [Required(ErrorMessage = "Venue is required.")]
        [StringLength(150)]
        public string? Venue { get; set; }

        [Required(ErrorMessage = "Capacity is required.")]
        [Range(1, 200000, ErrorMessage = "Capacity must be between 1 and 200,000.")]
        public int? Capacity { get; set; }

        public IFormFile? Image { get; set; }
        public bool RemoveImage { get; set; }

        public List<CategoryInput> Categories { get; set; } = new();

        // "draft" or "publish"
        public string? Intent { get; set; }

        [BindNever] public EventStatus Status { get; set; } = EventStatus.Draft;
        [BindNever] public string? ExistingImage { get; set; }
        [BindNever] public Dictionary<int, int> Held { get; set; } = new();
        [BindNever] public List<string> Problems { get; set; } = new();
    }

    public class CategoryInput
    {
        public int Id { get; set; }

        [StringLength(50)]
        public string? Name { get; set; }

        [StringLength(200)]
        public string? Description { get; set; }

        public decimal? Price { get; set; }
        public int? Quantity { get; set; }
    }

    // Admin events list
    public class EventListViewModel
    {
        public string? Search { get; set; }
        public EventType? Type { get; set; }
        public EventStatus? Status { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }

        [BindNever] public List<EventRow> Rows { get; set; } = new();
        [BindNever] public Dictionary<EventStatus, int> StatusCounts { get; set; } = new();
        [BindNever] public int Total { get; set; }
    }

    // Public catalogue
    public class CatalogueViewModel
    {
        public string? Search { get; set; }
        public EventType? Type { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public bool AvailableOnly { get; set; }

        [BindNever] public List<EventRow> Results { get; set; } = new();
    }

    // Event details (public page and admin page)
    public class EventDetailsViewModel
    {
        public Event Event { get; set; } = null!;
        public List<CategoryStat> Categories { get; set; } = new();
        public string? NotBookableReason { get; set; }
        public int MaxPerBooking { get; set; } = 10;

        // Admin only
        public List<Booking> RecentBookings { get; set; } = new();
        public List<ActivityLog> Timeline { get; set; } = new();
        public decimal Revenue { get; set; }

        public int Allocated => Categories.Sum(c => c.Category.Quantity);
        public int Held => Categories.Sum(c => c.Held);
        public int Sold => Categories.Sum(c => c.Sold);
        public int Remaining => Categories.Sum(c => c.Remaining);
    }

    public class CategoryListViewModel
    {
        public string? Search { get; set; }
        public int? EventId { get; set; }
        [BindNever] public SelectList? Events { get; set; }
        [BindNever] public List<CategoryStat> Rows { get; set; } = new();
    }

    // ===================== Bookings =====================

    public class BookingReviewViewModel
    {
        public Event Event { get; set; } = null!;
        public TicketCategory Category { get; set; } = null!;
        public int Quantity { get; set; }
        public int Remaining { get; set; }
        public decimal Total => Category.Price * Quantity;
        public string? Error { get; set; }
    }

    public class BookingListViewModel
    {
        public string? Search { get; set; }
        public BookingStatus? Status { get; set; }
        public int? EventId { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }

        [BindNever] public List<Booking> Results { get; set; } = new();
        [BindNever] public SelectList? Events { get; set; }
        [BindNever] public Dictionary<BookingStatus, int> StatusCounts { get; set; } = new();
    }

    public class BookingDetailsViewModel
    {
        public Booking Booking { get; set; } = null!;
        public List<ActivityLog> Timeline { get; set; } = new();
        public bool IsCustomerView { get; set; }
        public string? CancelBlockedReason { get; set; }   // null = can cancel
        public bool CanMarkPaid { get; set; }
        public bool CanDemoPay { get; set; }
        public int CancelDeadlineHours { get; set; }
    }

    // Staff-assisted booking at the ticket office
    public class NewBookingViewModel
    {
        [Required(ErrorMessage = "Choose a customer.")]
        [Display(Name = "Customer")]
        public int? CustomerId { get; set; }

        [Required(ErrorMessage = "Choose an event.")]
        [Display(Name = "Event")]
        public int? EventId { get; set; }

        [Required(ErrorMessage = "Choose a ticket category.")]
        [Display(Name = "Ticket category")]
        public int? TicketCategoryId { get; set; }

        [Required(ErrorMessage = "Enter a quantity.")]
        [Range(1, 1000, ErrorMessage = "Quantity must be at least 1.")]
        public int? Quantity { get; set; } = 1;

        // "pending" or "paid"
        public string PaymentStatus { get; set; } = "paid";

        [Display(Name = "Payment method")]
        public PaymentMethod? PaymentMethod { get; set; } = Models.PaymentMethod.Cash;

        [StringLength(100)]
        [Display(Name = "Payment reference (optional)")]
        public string? PaymentReference { get; set; }

        [BindNever] public List<User> Customers { get; set; } = new();
        [BindNever] public List<EventDetailsViewModel> Events { get; set; } = new();
    }

    // ===================== Dashboards & home =====================

    public class DashboardViewModel
    {
        public int TotalEvents { get; set; }
        public int UpcomingEvents { get; set; }
        public int CompletedEvents { get; set; }
        public int TicketsSold { get; set; }        // paid
        public int TicketsReserved { get; set; }    // pending payment
        public decimal Revenue { get; set; }        // paid only
        public decimal PendingAmount { get; set; }
        public bool ShowRevenue { get; set; }
        public List<EventRow> Inventory { get; set; } = new();
        public List<Booking> RecentBookings { get; set; } = new();
        public List<ChartSlice> SalesByEvent { get; set; } = new();
        public List<ChartSlice> RevenueByMonth { get; set; } = new();
        public List<ChartSlice> TicketsByWeek { get; set; } = new();
    }

    public class CustomerDashboardViewModel
    {
        public List<EventRow> UpcomingEvents { get; set; } = new();
        public List<Booking> ActiveBookings { get; set; } = new();
        public List<Booking> History { get; set; } = new();
    }

    public class HomeViewModel
    {
        public string StadiumName { get; set; } = string.Empty;
        public string Tagline { get; set; } = string.Empty;
        public string? HeroImage { get; set; }
        public List<EventRow> Featured { get; set; } = new();
        public int UpcomingCount { get; set; }
    }

    public class MyBookingsViewModel
    {
        public string Tab { get; set; } = "current";
        public List<Booking> Current { get; set; } = new();
        public List<Booking> Past { get; set; } = new();
    }

    // ===================== Reports =====================
    public class ReportViewModel
    {
        public string Range { get; set; } = "30";
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int? EventId { get; set; }
        public BookingStatus? Status { get; set; }
        public string RangeSummary { get; set; } = string.Empty;
        public SelectList? Events { get; set; }

        public List<Booking> Bookings { get; set; } = new();
        public List<EventRow> EventRows { get; set; } = new();
        public List<ChartSlice> RevenueByDay { get; set; } = new();
        public List<ChartSlice> SalesByEvent { get; set; } = new();

        public int BookingCount => Bookings.Count;
        public int TicketsSold => Bookings.Where(b => b.Status == BookingStatus.Paid).Sum(b => b.Quantity);
        public decimal Revenue => Bookings.Where(b => b.Status == BookingStatus.Paid).Sum(b => b.Total);
        public decimal Pending => Bookings.Where(b => b.Status == BookingStatus.PendingPayment).Sum(b => b.Total);
        public int Cancelled => Bookings.Count(b => b.Status == BookingStatus.Cancelled);
        public decimal AverageTicket => TicketsSold == 0 ? 0 : Math.Round(Revenue / TicketsSold, 0);
    }
}

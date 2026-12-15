using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Stadium.Data;
using Stadium.Models;

namespace Stadium.Services
{
    // ALL booking and inventory rules live here, so controllers and views never duplicate them.
    //  - Pending Payment and Paid bookings hold tickets; Cancelled and Expired release them.
    //  - Tickets sold / revenue = Paid bookings only.
    //  - Total = unit price x quantity (calculated here, never typed by a user).
    //  - No overbooking: the ticket category row is locked while a booking is created.
    public static class BookingRules
    {
        public static readonly BookingStatus[] Holding = { BookingStatus.PendingPayment, BookingStatus.Paid };

        // ---------- Availability ----------

        // Tickets held (pending + paid) per category, for many categories at once
        public static async Task<Dictionary<int, int>> HeldByCategoryAsync(AppDbContext db, IEnumerable<int> categoryIds)
        {
            var ids = categoryIds.Distinct().ToList();
            return await db.Bookings
                .Where(b => ids.Contains(b.TicketCategoryId) && (b.Status == BookingStatus.PendingPayment || b.Status == BookingStatus.Paid))
                .GroupBy(b => b.TicketCategoryId)
                .Select(g => new { g.Key, Qty = g.Sum(b => b.Quantity) })
                .ToDictionaryAsync(x => x.Key, x => x.Qty);
        }

        // Paid tickets per category
        public static async Task<Dictionary<int, int>> SoldByCategoryAsync(AppDbContext db, IEnumerable<int> categoryIds)
        {
            var ids = categoryIds.Distinct().ToList();
            return await db.Bookings
                .Where(b => ids.Contains(b.TicketCategoryId) && b.Status == BookingStatus.Paid)
                .GroupBy(b => b.TicketCategoryId)
                .Select(g => new { g.Key, Qty = g.Sum(b => b.Quantity) })
                .ToDictionaryAsync(x => x.Key, x => x.Qty);
        }

        // Only published, upcoming events accept bookings
        public static string? WhyNotBookable(Event e)
        {
            if (e.Status == EventStatus.Cancelled) return "This event was cancelled.";
            if (e.Status == EventStatus.Completed) return "This event has already taken place.";
            if (e.Status != EventStatus.Published) return "This event is not open for booking yet.";
            if (e.StartAt <= DateTime.Now) return "Bookings closed when the event started.";
            return null;
        }

        // ---------- Create a booking (customer online or staff at the ticket office) ----------
        public class CreateRequest
        {
            public int CustomerId { get; set; }
            public int TicketCategoryId { get; set; }
            public int Quantity { get; set; }
            public BookingChannel Channel { get; set; }
            public int CreatedById { get; set; }
            public bool MarkPaid { get; set; }
            public PaymentMethod? PaymentMethod { get; set; }
            public string? PaymentReference { get; set; }
        }

        public static async Task<(Booking? Booking, string? Error)> CreateAsync(AppDbContext db, SettingsService settings, CreateRequest r)
        {
            var max = settings.GetInt("MaxTicketsPerBooking", 10);
            if (r.Quantity < 1) return (null, "Choose at least one ticket.");
            if (r.Quantity > max) return (null, $"You can book at most {max} tickets at once.");

            var customer = await db.Users.FirstOrDefaultAsync(u => u.Id == r.CustomerId && u.Role == Roles.Customer);
            if (customer == null) return (null, "The customer does not exist.");
            if (!customer.IsActive) return (null, "This customer account is deactivated.");

            // One transaction: lock the category row so two people cannot buy the last tickets at the same time
            await using var tx = await db.Database.BeginTransactionAsync();

            // (ToListAsync runs the SQL exactly as written — no extra wrapping around FOR UPDATE)
            var locked = await db.TicketCategories
                .FromSqlInterpolated($"SELECT * FROM stadium.\"TicketCategories\" WHERE \"Id\" = {r.TicketCategoryId} FOR UPDATE")
                .ToListAsync();
            var category = locked.FirstOrDefault();
            if (category == null) return (null, "The ticket category does not exist.");

            var ev = await db.Events.FirstAsync(e => e.Id == category.EventId);
            var closed = WhyNotBookable(ev);
            if (closed != null) return (null, closed);

            var held = await db.Bookings
                .Where(b => b.TicketCategoryId == category.Id && (b.Status == BookingStatus.PendingPayment || b.Status == BookingStatus.Paid))
                .SumAsync(b => (int?)b.Quantity) ?? 0;
            var remaining = category.Quantity - held;
            if (remaining <= 0) return (null, $"{category.Name} tickets are sold out.");
            if (r.Quantity > remaining) return (null, $"Only {remaining} {category.Name} ticket(s) are left.");

            var now = DateTime.Now;
            var expiry = now.AddHours(settings.GetInt("BookingExpiryHours", 48));
            var booking = new Booking
            {
                Reference = await NewReferenceAsync(db),
                CustomerId = customer.Id,
                EventId = ev.Id,
                TicketCategoryId = category.Id,
                Quantity = r.Quantity,
                UnitPrice = category.Price,
                Total = category.Price * r.Quantity,
                Channel = r.Channel,
                Status = BookingStatus.PendingPayment,
                ExpiresAt = expiry < ev.StartAt ? expiry : ev.StartAt,
                CreatedById = r.CreatedById,
                CreatedAt = now,
                UpdatedAt = now
            };
            if (r.MarkPaid)
            {
                booking.Status = BookingStatus.Paid;
                booking.PaymentMethod = r.PaymentMethod ?? PaymentMethod.Cash;
                booking.PaymentReference = string.IsNullOrWhiteSpace(r.PaymentReference) ? null : r.PaymentReference.Trim();
                booking.PaidAt = now;
                booking.PaidById = r.CreatedById;
            }

            db.Bookings.Add(booking);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return (booking, null);
        }

        // ---------- Payment and cancellation ----------
        public static string? WhyCannotMarkPaid(Booking b)
        {
            if (b.Status == BookingStatus.Paid) return "This booking is already paid.";
            if (b.Status != BookingStatus.PendingPayment) return $"A {b.Status} booking cannot be paid.";
            return null;
        }

        // Customers: own booking, Pending or Paid, until the deadline before the event
        public static string? WhyCustomerCannotCancel(Booking b, Event e, int deadlineHours)
        {
            if (!b.IsActive) return "Only pending or paid bookings can be cancelled.";
            if (e.StartAt - DateTime.Now < TimeSpan.FromHours(deadlineHours))
                return $"Online cancellation closes {deadlineHours} hours before the event. Please contact the ticket office.";
            return null;
        }

        // Staff / admin: any pending or paid booking for an event that has not finished
        public static string? WhyStaffCannotCancel(Booking b, Event e)
        {
            if (!b.IsActive) return "Only pending or paid bookings can be cancelled.";
            if (e.Status == EventStatus.Completed) return "The event is completed; its bookings are kept as history.";
            return null;
        }

        // ---------- Housekeeping (runs at most once a minute) ----------
        private static DateTime _lastRun = DateTime.MinValue;
        private static readonly object _lock = new();

        // Expire unpaid bookings and complete events that have ended
        public static async Task HousekeepingAsync(AppDbContext db)
        {
            lock (_lock)
            {
                if (DateTime.Now - _lastRun < TimeSpan.FromMinutes(1)) return;
                _lastRun = DateTime.Now;
            }
            var now = DateTime.Now;
            var cutoff = now.AddHours(-4);

            await db.Bookings
                .Where(b => b.Status == BookingStatus.PendingPayment && b.ExpiresAt != null && b.ExpiresAt < now)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, BookingStatus.Expired).SetProperty(b => b.UpdatedAt, now));

            await db.Events
                .Where(e => e.Status == EventStatus.Published && (e.EndAt != null ? e.EndAt < now : e.StartAt < cutoff))
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, EventStatus.Completed).SetProperty(e => e.UpdatedAt, now));
        }

        // e.g. BK-7K3QXM (no confusing characters such as 0/O and 1/I)
        public static async Task<string> NewReferenceAsync(AppDbContext db)
        {
            const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            while (true)
            {
                var code = "BK-" + new string(Enumerable.Range(0, 6).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray());
                if (!await db.Bookings.AnyAsync(b => b.Reference == code))
                    return code;
            }
        }
    }
}

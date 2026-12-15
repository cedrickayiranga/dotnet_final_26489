using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Stadium.Data;
using Stadium.Models;
using Stadium.Models.ViewModels;
using Stadium.Services;

namespace Stadium.Controllers
{
    // FR 6.6 Booking, 6.7 Payment recording, 6.8 Cancellation.
    // Customer: Review -> Create -> Confirmation, My bookings, cancel, demo payment.
    // Staff: list, staff-assisted booking, mark paid, cancel.
    [Authorize]
    public class BookingsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly SettingsService _settings;
        private readonly ActivityLogger _activity;
        private readonly IEmailSender _email;

        public BookingsController(AppDbContext db, CurrentUser me, SettingsService settings, ActivityLogger activity, IEmailSender email)
        {
            _db = db;
            _me = me;
            _settings = settings;
            _activity = activity;
            _email = email;
        }

        private string Currency => _settings.Get("Currency", "RWF");

        // =====================================================================
        // CUSTOMER BOOKING JOURNEY
        // =====================================================================

        // Step 1: review the booking (category, quantity, total) before confirming
        public async Task<IActionResult> Review(int eventId, int categoryId, int quantity = 1)
        {
            if (_me.Has(Permissions.ManageBookings) && !_me.IsCustomer)
                return RedirectToAction(nameof(New), new { eventId, categoryId, quantity });
            if (!_me.Has(Permissions.BookTickets)) return Forbid();

            var category = await _db.TicketCategories.Include(c => c.Event).FirstOrDefaultAsync(c => c.Id == categoryId && c.EventId == eventId);
            if (category == null) return NotFound();

            var held = (await BookingRules.HeldByCategoryAsync(_db, new[] { category.Id })).GetValueOrDefault(category.Id);
            var vm = new BookingReviewViewModel
            {
                Event = category.Event!,
                Category = category,
                Quantity = Math.Max(1, quantity),
                Remaining = Math.Max(0, category.Quantity - held)
            };
            var max = _settings.GetInt("MaxTicketsPerBooking", 10);
            vm.Error = BookingRules.WhyNotBookable(category.Event!)
                       ?? (vm.Remaining == 0 ? $"{category.Name} tickets are sold out." : null)
                       ?? (vm.Quantity > vm.Remaining ? $"Only {vm.Remaining} {category.Name} ticket(s) are left." : null)
                       ?? (vm.Quantity > max ? $"You can book at most {max} tickets at once." : null);
            return View(vm);
        }

        // Step 2: confirm (availability is checked again inside a locked transaction)
        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.BookTickets)]
        public async Task<IActionResult> Create(int categoryId, int quantity)
        {
            var (booking, error) = await BookingRules.CreateAsync(_db, _settings, new BookingRules.CreateRequest
            {
                CustomerId = _me.Id, TicketCategoryId = categoryId, Quantity = quantity,
                Channel = BookingChannel.Online, CreatedById = _me.Id
            });
            if (booking == null)
            {
                var cat = await _db.TicketCategories.FindAsync(categoryId);
                TempData["Error"] = error;
                return cat == null ? RedirectToAction("Catalogue", "Events")
                                   : RedirectToAction("Show", "Events", new { id = cat.EventId });
            }

            await LoadAsync(booking);
            _activity.Log(_me.Id, "Booking created", $"{booking.Reference}: {booking.Quantity} × {booking.TicketCategory!.Name}, {Money(booking.Total)} (online).", booking.Event, booking);
            await _email.NotifyAsync(booking.Customer!, "booking", $"Booking received — {booking.Reference}",
                $"Your booking {booking.Reference} for \"{booking.Event!.Name}\" ({booking.Event.StartAt:dd MMM yyyy HH:mm}) is waiting for payment.\n" +
                $"{booking.Quantity} × {booking.TicketCategory.Name} = {Money(booking.Total)}.\n" +
                $"Pay before {booking.ExpiresAt:dd MMM yyyy HH:mm} or the booking expires.", booking.Id, booking.EventId);
            await _db.SaveChangesAsync();

            return RedirectToAction(nameof(Confirmation), new { id = booking.Id });
        }

        // Printable confirmation with the booking reference
        public async Task<IActionResult> Confirmation(int id)
        {
            var b = await FindVisibleAsync(id);
            if (b == null) return NotFound();
            ViewBag.Support = _settings.Get("SupportPhone");
            ViewBag.StadiumName = _settings.Get("StadiumName", "Stadium");
            ViewBag.AllowDemo = _settings.GetBool("AllowDemoPayment") && b.CustomerId == _me.Id && b.Status == BookingStatus.PendingPayment;
            return View(b);
        }

        // My bookings (customer)
        [RequirePermission(Permissions.BookTickets)]
        public async Task<IActionResult> Mine(string? tab)
        {
            var all = await _db.Bookings.Include(b => b.Event).Include(b => b.TicketCategory)
                .Where(b => b.CustomerId == _me.Id).OrderByDescending(b => b.CreatedAt).ToListAsync();
            var now = DateTime.Now;
            return View(new MyBookingsViewModel
            {
                Tab = tab == "past" ? "past" : "current",
                Current = all.Where(b => b.IsActive && b.Event!.StartAt > now).OrderBy(b => b.Event!.StartAt).ToList(),
                Past = all.Where(b => !b.IsActive || b.Event!.StartAt <= now).ToList()
            });
        }

        // Booking details (customer: own booking; staff: any)
        public async Task<IActionResult> Details(int id)
        {
            var b = await FindVisibleAsync(id);
            if (b == null) return NotFound();

            var customerView = b.CustomerId == _me.Id && _me.IsCustomer;
            var deadline = _settings.GetInt("CancelDeadlineHours", 24);
            var vm = new BookingDetailsViewModel
            {
                Booking = b,
                IsCustomerView = customerView,
                CancelDeadlineHours = deadline,
                CancelBlockedReason = customerView
                    ? BookingRules.WhyCustomerCannotCancel(b, b.Event!, deadline)
                    : _me.Has(Permissions.ManageBookings) ? BookingRules.WhyStaffCannotCancel(b, b.Event!) : "You cannot cancel bookings.",
                CanMarkPaid = !customerView && _me.Has(Permissions.ManageBookings) && BookingRules.WhyCannotMarkPaid(b) == null,
                CanDemoPay = customerView && _settings.GetBool("AllowDemoPayment") && b.Status == BookingStatus.PendingPayment,
                Timeline = customerView ? new List<ActivityLog>() :
                    await _db.ActivityLogs.Include(a => a.User).Where(a => a.BookingId == id).OrderByDescending(a => a.CreatedAt).ToListAsync()
            };

            // Opening a booking clears its notifications
            var unread = await _db.Notifications.Where(n => n.UserId == _me.Id && n.BookingId == id && !n.IsRead).ToListAsync();
            if (unread.Any()) { unread.ForEach(n => n.IsRead = true); await _db.SaveChangesAsync(); }

            return View(vm);
        }

        // Cancel (customer: own + before deadline; staff: any active booking)
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancel(int id, string? reason)
        {
            var b = await FindVisibleAsync(id, track: true);
            if (b == null) return NotFound();

            var customerView = b.CustomerId == _me.Id && _me.IsCustomer;
            string? why;
            if (customerView) why = BookingRules.WhyCustomerCannotCancel(b, b.Event!, _settings.GetInt("CancelDeadlineHours", 24));
            else if (_me.Has(Permissions.ManageBookings))
            {
                why = BookingRules.WhyStaffCannotCancel(b, b.Event!);
                if (why == null && string.IsNullOrWhiteSpace(reason)) why = "Please give a reason for the cancellation.";
            }
            else return Forbid();

            if (why != null)
            {
                TempData["Error"] = why;
                return RedirectToAction(nameof(Details), new { id });
            }

            var wasPaid = b.Status == BookingStatus.Paid;
            b.Status = BookingStatus.Cancelled;
            b.CancelledAt = DateTime.Now;
            b.CancelledById = _me.Id;
            b.CancelReason = string.IsNullOrWhiteSpace(reason) ? "Cancelled by the customer." : (reason.Trim().Length > 300 ? reason.Trim()[..300] : reason.Trim());
            b.UpdatedAt = DateTime.Now;

            _activity.Log(_me.Id, "Booking cancelled", $"{b.Reference} cancelled ({b.Quantity} ticket(s) released): {b.CancelReason}", b.Event, b);
            if (!customerView)
                await _email.NotifyAsync(b.Customer!, "cancelled", $"Booking cancelled — {b.Reference}",
                    $"Your booking {b.Reference} for \"{b.Event!.Name}\" was cancelled by the stadium office.\nReason: {b.CancelReason}" +
                    (wasPaid ? "\nPlease contact the ticket office about your payment." : ""), b.Id, b.EventId);
            await _db.SaveChangesAsync();

            // Cancelling is not a refund (refunds are outside this version)
            TempData["Success"] = $"Booking {b.Reference} cancelled. The tickets are available again." +
                                  (wasPaid ? " This does not process a refund — refunds are handled by the ticket office." : "");
            return RedirectToAction(nameof(Details), new { id });
        }

        // Clearly labelled demonstration payment (no real money moves)
        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.BookTickets)]
        public async Task<IActionResult> DemoPay(int id)
        {
            if (!_settings.GetBool("AllowDemoPayment")) return Forbid();
            var b = await FindVisibleAsync(id, track: true);
            if (b == null || b.CustomerId != _me.Id) return NotFound();
            var why = BookingRules.WhyCannotMarkPaid(b);
            if (why != null) { TempData["Error"] = why; return RedirectToAction(nameof(Details), new { id }); }

            MarkPaid(b, PaymentMethod.Demo, "DEMO-" + DateTime.Now.ToString("HHmmss"));
            _activity.Log(_me.Id, "Payment recorded", $"{b.Reference}: demonstration payment confirmed by the customer (no real transaction).", b.Event, b);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Demonstration payment recorded. Your booking is now Paid. (No real money was charged.)";
            return RedirectToAction(nameof(Confirmation), new { id });
        }

        // =====================================================================
        // STAFF / ADMIN
        // =====================================================================

        [RequirePermission(Permissions.ManageBookings)]
        public async Task<IActionResult> Index(BookingListViewModel filter)
        {
            var q = _db.Bookings.Include(b => b.Customer).Include(b => b.Event).Include(b => b.TicketCategory).AsQueryable();

            var counts = await _db.Bookings.GroupBy(b => b.Status).Select(g => new { g.Key, C = g.Count() }).ToListAsync();
            foreach (var s in Enum.GetValues<BookingStatus>()) filter.StatusCounts[s] = counts.FirstOrDefault(c => c.Key == s)?.C ?? 0;

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var t = $"%{filter.Search.Trim()}%";
                q = q.Where(b => EF.Functions.ILike(b.Reference, t) || EF.Functions.ILike(b.Customer!.FullName, t)
                                 || EF.Functions.ILike(b.Customer.Email, t) || (b.Customer.Phone != null && EF.Functions.ILike(b.Customer.Phone, t)));
            }
            if (filter.Status.HasValue) q = q.Where(b => b.Status == filter.Status.Value);
            if (filter.EventId.HasValue) q = q.Where(b => b.EventId == filter.EventId.Value);
            if (filter.From.HasValue) { var f = filter.From.Value.Date; q = q.Where(b => b.CreatedAt >= f); }
            if (filter.To.HasValue) { var t2 = filter.To.Value.Date.AddDays(1); q = q.Where(b => b.CreatedAt < t2); }

            filter.Results = await q.OrderByDescending(b => b.CreatedAt).Take(500).ToListAsync();
            var events = await _db.Events.OrderByDescending(e => e.StartAt).Select(e => new { e.Id, e.Name }).ToListAsync();
            filter.Events = new SelectList(events, "Id", "Name", filter.EventId);
            return View(filter);
        }

        // Staff-assisted booking (ticket office)
        [RequirePermission(Permissions.ManageBookings)]
        public async Task<IActionResult> New(int? customerId, int? eventId, int? categoryId, int? quantity)
        {
            var vm = new NewBookingViewModel { CustomerId = customerId, EventId = eventId, TicketCategoryId = categoryId, Quantity = quantity ?? 1 };
            await FillNewAsync(vm);
            return View(vm);
        }

        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.ManageBookings)]
        public async Task<IActionResult> New(NewBookingViewModel model)
        {
            var paid = model.PaymentStatus == "paid";
            if (paid && model.PaymentMethod is null or PaymentMethod.Demo)
                ModelState.AddModelError(nameof(model.PaymentMethod), "Choose how the customer paid.");

            if (ModelState.IsValid)
            {
                // The category must belong to the chosen event
                var ok = await _db.TicketCategories.AnyAsync(c => c.Id == model.TicketCategoryId && c.EventId == model.EventId);
                if (!ok) ModelState.AddModelError(nameof(model.TicketCategoryId), "Choose a ticket category of the selected event.");
            }

            if (ModelState.IsValid)
            {
                var (booking, error) = await BookingRules.CreateAsync(_db, _settings, new BookingRules.CreateRequest
                {
                    CustomerId = model.CustomerId!.Value, TicketCategoryId = model.TicketCategoryId!.Value, Quantity = model.Quantity!.Value,
                    Channel = BookingChannel.Counter, CreatedById = _me.Id,
                    MarkPaid = paid, PaymentMethod = model.PaymentMethod, PaymentReference = model.PaymentReference
                });
                if (booking != null)
                {
                    await LoadAsync(booking);
                    _activity.Log(_me.Id, "Booking created", $"{booking.Reference}: {booking.Quantity} × {booking.TicketCategory!.Name}, {Money(booking.Total)} (ticket office).", booking.Event, booking);
                    if (paid)
                        _activity.Log(_me.Id, "Payment recorded", $"{booking.Reference} paid by {booking.PaymentMethod!.Value.DisplayName()}.", booking.Event, booking);
                    await _email.NotifyAsync(booking.Customer!, paid ? "payment" : "booking",
                        $"{(paid ? "Tickets confirmed" : "Booking received")} — {booking.Reference}",
                        $"{booking.Quantity} × {booking.TicketCategory.Name} for \"{booking.Event!.Name}\" ({booking.Event.StartAt:dd MMM yyyy HH:mm}). Total {Money(booking.Total)}. Status: {booking.Status.DisplayName()}.",
                        booking.Id, booking.EventId);
                    await _db.SaveChangesAsync();

                    TempData["Success"] = $"Booking {booking.Reference} recorded ({booking.Status.DisplayName()}).";
                    return RedirectToAction(nameof(Confirmation), new { id = booking.Id });
                }
                ModelState.AddModelError(string.Empty, error!);
            }

            await FillNewAsync(model);
            return View(model);
        }

        // Record a payment received at the office / by mobile money
        [HttpPost, ValidateAntiForgeryToken]
        [RequirePermission(Permissions.ManageBookings)]
        public async Task<IActionResult> MarkPaid(int id, PaymentMethod? method, string? reference)
        {
            var b = await FindVisibleAsync(id, track: true);
            if (b == null) return NotFound();
            var why = BookingRules.WhyCannotMarkPaid(b);
            if (why == null && (method == null || method == PaymentMethod.Demo)) why = "Choose how the customer paid.";
            if (why != null) { TempData["Error"] = why; return RedirectToAction(nameof(Details), new { id }); }

            MarkPaid(b, method!.Value, reference);
            _activity.Log(_me.Id, "Payment recorded", $"{b.Reference} marked paid ({method.Value.DisplayName()}{(string.IsNullOrWhiteSpace(reference) ? "" : ", ref " + reference.Trim())}).", b.Event, b);
            await _email.NotifyAsync(b.Customer!, "payment", $"Payment received — {b.Reference}",
                $"Your payment of {Money(b.Total)} for \"{b.Event!.Name}\" was recorded. Show your booking reference {b.Reference} at the gate.", b.Id, b.EventId);
            await _db.SaveChangesAsync();

            TempData["Success"] = $"{b.Reference} marked as paid.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // =====================================================================
        // helpers
        // =====================================================================

        // Customers only see their own bookings; staff see all
        private async Task<Booking?> FindVisibleAsync(int id, bool track = false)
        {
            var q = _db.Bookings.Include(b => b.Customer).Include(b => b.Event).Include(b => b.TicketCategory)
                .Include(b => b.PaidBy).Include(b => b.CancelledBy).Include(b => b.CreatedBy).AsQueryable();
            if (!track) q = q.AsNoTracking();
            var b = await q.FirstOrDefaultAsync(x => x.Id == id);
            if (b == null) return null;
            if (b.CustomerId == _me.Id) return b;
            return _me.Has(Permissions.ManageBookings) || _me.Has(Permissions.ViewEvents) ? b : null;
        }

        private async Task LoadAsync(Booking b)
        {
            await _db.Entry(b).Reference(x => x.Customer).LoadAsync();
            await _db.Entry(b).Reference(x => x.Event).LoadAsync();
            await _db.Entry(b).Reference(x => x.TicketCategory).LoadAsync();
        }

        private void MarkPaid(Booking b, PaymentMethod method, string? reference)
        {
            b.Status = BookingStatus.Paid;
            b.PaymentMethod = method;
            b.PaymentReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
            b.PaidAt = DateTime.Now;
            b.PaidById = _me.Id;
            b.UpdatedAt = DateTime.Now;
        }

        private async Task FillNewAsync(NewBookingViewModel vm)
        {
            vm.Customers = await _db.Users.Where(u => u.Role == Roles.Customer && u.IsActive).OrderBy(u => u.FullName).ToListAsync();
            var events = await _db.Events.Include(e => e.Categories)
                .Where(e => e.Status == EventStatus.Published && e.StartAt > DateTime.Now).OrderBy(e => e.StartAt).ToListAsync();
            foreach (var e in events)
                vm.Events.Add(new EventDetailsViewModel { Event = e, Categories = await EventStats.CategoriesAsync(_db, e.Categories) });
        }

        private string Money(decimal amount) => UiHelpers.Money(amount, Currency);
    }
}

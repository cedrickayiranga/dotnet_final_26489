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
    // FR 6.3 Event management + FR 6.4 Ticket categories and inventory.
    // Public: Catalogue + Show. Admin/staff: Index, Details, Create/Edit, Publish, Cancel, Delete, Categories.
    public class EventsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly SettingsService _settings;
        private readonly FileStorage _files;
        private readonly ActivityLogger _activity;
        private readonly IEmailSender _email;

        public EventsController(AppDbContext db, CurrentUser me, SettingsService settings, FileStorage files,
            ActivityLogger activity, IEmailSender email)
        {
            _db = db;
            _me = me;
            _settings = settings;
            _files = files;
            _activity = activity;
            _email = email;
        }

        // =====================================================================
        // PUBLIC
        // =====================================================================

        // GET /Events/Catalogue — only published events
        public async Task<IActionResult> Catalogue(CatalogueViewModel filter)
        {
            var q = _db.Events.Where(e => e.Status == EventStatus.Published && e.StartAt > DateTime.Now);
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var t = $"%{filter.Search.Trim()}%";
                q = q.Where(e => EF.Functions.ILike(e.Name, t) || EF.Functions.ILike(e.Venue, t));
            }
            if (filter.Type.HasValue) q = q.Where(e => e.Type == filter.Type.Value);
            if (filter.From.HasValue) { var f = filter.From.Value.Date; q = q.Where(e => e.StartAt >= f); }
            if (filter.To.HasValue) { var t2 = filter.To.Value.Date.AddDays(1); q = q.Where(e => e.StartAt < t2); }

            var rows = await EventStats.RowsAsync(_db, await q.OrderBy(e => e.StartAt).ToListAsync());
            filter.Results = filter.AvailableOnly ? rows.Where(r => r.Remaining > 0).ToList() : rows;
            return View(filter);
        }

        // GET /Events/Show/5 — public event page with ticket categories and the booking form
        public async Task<IActionResult> Show(int id)
        {
            var ev = await _db.Events.Include(e => e.Categories).FirstOrDefaultAsync(e => e.Id == id);
            if (ev == null) return NotFound();
            // Drafts are never public (staff can preview them in the admin page)
            if (ev.Status == EventStatus.Draft) return _me.Has(Permissions.ViewEvents) ? RedirectToAction(nameof(Details), new { id }) : NotFound();

            return View(new EventDetailsViewModel
            {
                Event = ev,
                Categories = await EventStats.CategoriesAsync(_db, ev.Categories),
                NotBookableReason = BookingRules.WhyNotBookable(ev),
                MaxPerBooking = _settings.GetInt("MaxTicketsPerBooking", 10)
            });
        }

        // GET /Events/Image/5 — event banner (files live in Controllers/Data/uploads/events)
        public async Task<IActionResult> Image(int id)
        {
            var ev = await _db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id);
            if (ev?.ImageFile == null) return NotFound();
            var path = _files.EventImagePath(ev.ImageFile);
            if (!System.IO.File.Exists(path)) return NotFound();
            var type = Path.GetExtension(path).ToLowerInvariant() switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
            return PhysicalFile(path, type);
        }

        // =====================================================================
        // ADMIN / STAFF
        // =====================================================================

        [Authorize, RequirePermission(Permissions.ViewEvents)]
        public async Task<IActionResult> Index(EventListViewModel filter)
        {
            var all = await _db.Events.AsNoTracking().ToListAsync();
            foreach (var s in Enum.GetValues<EventStatus>()) filter.StatusCounts[s] = all.Count(e => e.Status == s);
            filter.Total = all.Count;

            IEnumerable<Event> q = all;
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var t = filter.Search.Trim().ToLower();
                q = q.Where(e => e.Name.ToLower().Contains(t) || e.Venue.ToLower().Contains(t));
            }
            if (filter.Type.HasValue) q = q.Where(e => e.Type == filter.Type.Value);
            if (filter.Status.HasValue) q = q.Where(e => e.Status == filter.Status.Value);
            if (filter.From.HasValue) q = q.Where(e => e.StartAt.Date >= filter.From.Value.Date);
            if (filter.To.HasValue) q = q.Where(e => e.StartAt.Date <= filter.To.Value.Date);

            filter.Rows = await EventStats.RowsAsync(_db, q.OrderByDescending(e => e.StartAt).ToList());
            return View(filter);
        }

        [Authorize, RequirePermission(Permissions.ViewEvents)]
        public async Task<IActionResult> Details(int id)
        {
            var ev = await _db.Events.Include(e => e.Categories).Include(e => e.CreatedBy).FirstOrDefaultAsync(e => e.Id == id);
            if (ev == null) return NotFound();

            var vm = new EventDetailsViewModel
            {
                Event = ev,
                Categories = await EventStats.CategoriesAsync(_db, ev.Categories),
                NotBookableReason = BookingRules.WhyNotBookable(ev),
                RecentBookings = await _db.Bookings.Include(b => b.Customer).Include(b => b.TicketCategory)
                    .Where(b => b.EventId == id).OrderByDescending(b => b.CreatedAt).Take(10).ToListAsync(),
                Timeline = await _db.ActivityLogs.Include(a => a.User).Where(a => a.EventId == id && a.BookingId == null)
                    .OrderByDescending(a => a.CreatedAt).Take(30).ToListAsync(),
                Revenue = await _db.Bookings.Where(b => b.EventId == id && b.Status == BookingStatus.Paid).SumAsync(b => (decimal?)b.Total) ?? 0
            };
            return View(vm);
        }

        // ---------- Create ----------
        [Authorize, RequirePermission(Permissions.ManageEvents)]
        public IActionResult Create() => View("Form", new EventFormViewModel
        {
            Venue = _settings.Get("DefaultVenue", "Main stadium"),
            Date = DateTime.Today.AddDays(14),
            StartTime = new TimeSpan(15, 0, 0),
            Categories = new List<CategoryInput>
            {
                new() { Name = "Standard" }, new() { Name = "Premium" }, new() { Name = "VIP" }
            }
        });

        [HttpPost, ValidateAntiForgeryToken]
        [Authorize, RequirePermission(Permissions.ManageEvents)]
        public async Task<IActionResult> Create(EventFormViewModel model)
        {
            var publish = model.Intent == "publish";
            Validate(model, null, new Dictionary<int, int>(), publish);
            if (!ModelState.IsValid) return FormAgain(model, null);

            var ev = new Event { CreatedById = _me.Id, CreatedAt = DateTime.Now };
            Copy(model, ev);
            ev.Status = publish ? EventStatus.Published : EventStatus.Draft;
            if (model.Image != null) ev.ImageFile = await _files.SaveEventImageAsync(model.Image);

            var order = 1;
            foreach (var c in ActiveRows(model))
                ev.Categories.Add(new TicketCategory { Name = c.Name!.Trim(), Description = Clean(c.Description), Price = c.Price!.Value, Quantity = c.Quantity!.Value, SortOrder = order++ });

            _db.Events.Add(ev);
            _activity.Log(_me.Id, "Event created", $"\"{ev.Name}\" created as {ev.Status}.", ev);
            await _db.SaveChangesAsync();

            TempData["Success"] = publish ? $"\"{ev.Name}\" is published and visible to customers." : $"\"{ev.Name}\" saved as a draft.";
            return RedirectToAction(nameof(Details), new { id = ev.Id });
        }

        // ---------- Edit ----------
        [Authorize, RequirePermission(Permissions.ManageEvents)]
        public async Task<IActionResult> Edit(int id)
        {
            var ev = await _db.Events.Include(e => e.Categories).FirstOrDefaultAsync(e => e.Id == id);
            if (ev == null) return NotFound();
            if (ev.Status is EventStatus.Cancelled or EventStatus.Completed)
            {
                TempData["Error"] = $"A {ev.Status.DisplayName().ToLower()} event cannot be edited.";
                return RedirectToAction(nameof(Details), new { id });
            }
            var held = await BookingRules.HeldByCategoryAsync(_db, ev.Categories.Select(c => c.Id));
            return View("Form", new EventFormViewModel
            {
                Id = ev.Id, Name = ev.Name, Description = ev.Description, Type = ev.Type,
                Date = ev.StartAt.Date, StartTime = ev.StartAt.TimeOfDay, EndTime = ev.EndAt?.TimeOfDay,
                Venue = ev.Venue, Capacity = ev.Capacity, Status = ev.Status, ExistingImage = ev.ImageFile, Held = held,
                Categories = ev.Categories.OrderBy(c => c.SortOrder).Select(c => new CategoryInput
                {
                    Id = c.Id, Name = c.Name, Description = c.Description, Price = c.Price, Quantity = c.Quantity
                }).ToList()
            });
        }

        [HttpPost, ValidateAntiForgeryToken]
        [Authorize, RequirePermission(Permissions.ManageEvents)]
        public async Task<IActionResult> Edit(int id, EventFormViewModel model)
        {
            if (id != model.Id) return BadRequest();
            var ev = await _db.Events.Include(e => e.Categories).FirstOrDefaultAsync(e => e.Id == id);
            if (ev == null) return NotFound();
            if (ev.Status is EventStatus.Cancelled or EventStatus.Completed) return RedirectToAction(nameof(Details), new { id });

            var held = await BookingRules.HeldByCategoryAsync(_db, ev.Categories.Select(c => c.Id));
            var publish = model.Intent == "publish" || (ev.Status == EventStatus.Published && model.Intent != "draft");
            Validate(model, ev, held, publish);
            if (!ModelState.IsValid) return FormAgain(model, ev, held);

            Copy(model, ev);
            ev.UpdatedAt = DateTime.Now;
            var oldStatus = ev.Status;
            ev.Status = publish ? EventStatus.Published : EventStatus.Draft;

            if (model.RemoveImage && ev.ImageFile != null) { _files.DeleteEventImage(ev.ImageFile); ev.ImageFile = null; }
            if (model.Image != null) { _files.DeleteEventImage(ev.ImageFile); ev.ImageFile = await _files.SaveEventImageAsync(model.Image); }

            // Update / add / remove categories
            var rows = ActiveRows(model);
            var keepIds = rows.Where(r => r.Id != 0).Select(r => r.Id).ToHashSet();
            _db.TicketCategories.RemoveRange(ev.Categories.Where(c => !keepIds.Contains(c.Id)));   // only unbooked ones reach here
            var order = 1;
            foreach (var r in rows)
            {
                var cat = r.Id == 0 ? null : ev.Categories.FirstOrDefault(c => c.Id == r.Id);
                if (cat == null)
                {
                    cat = new TicketCategory { EventId = ev.Id, CreatedAt = DateTime.Now };
                    _db.TicketCategories.Add(cat);
                }
                cat.Name = r.Name!.Trim();
                cat.Description = Clean(r.Description);
                cat.Price = r.Price!.Value;
                cat.Quantity = r.Quantity!.Value;
                cat.SortOrder = order++;
                cat.UpdatedAt = DateTime.Now;
            }

            _activity.Log(_me.Id, oldStatus != ev.Status ? $"Event {ev.Status.DisplayName().ToLower()}" : "Event updated",
                $"\"{ev.Name}\" saved ({ev.Status}).", ev);
            await _db.SaveChangesAsync();

            TempData["Success"] = $"\"{ev.Name}\" saved{(ev.Status == EventStatus.Published ? " and published" : " as a draft")}.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // ---------- Cancel (keeps every booking as history) ----------
        [HttpPost, ValidateAntiForgeryToken]
        [Authorize, RequirePermission(Permissions.ManageEvents)]
        public async Task<IActionResult> Cancel(int id, string? reason)
        {
            var ev = await _db.Events.FirstOrDefaultAsync(e => e.Id == id);
            if (ev == null) return NotFound();
            if (ev.Status is EventStatus.Cancelled or EventStatus.Completed)
                return Back(id, "This event can no longer be cancelled.");
            if (string.IsNullOrWhiteSpace(reason)) return Back(id, "A reason is required to cancel an event.");

            ev.Status = EventStatus.Cancelled;
            ev.CancelReason = reason.Trim().Length > 300 ? reason.Trim()[..300] : reason.Trim();
            ev.UpdatedAt = DateTime.Now;

            // Active bookings are cancelled too (records kept; no automatic refund)
            var active = await _db.Bookings.Include(b => b.Customer)
                .Where(b => b.EventId == id && (b.Status == BookingStatus.PendingPayment || b.Status == BookingStatus.Paid)).ToListAsync();
            foreach (var b in active)
            {
                var wasPaid = b.Status == BookingStatus.Paid;
                b.Status = BookingStatus.Cancelled;
                b.CancelledAt = DateTime.Now;
                b.CancelledById = _me.Id;
                b.CancelReason = "Event cancelled: " + ev.CancelReason;
                b.UpdatedAt = DateTime.Now;
                _activity.Log(_me.Id, "Booking cancelled", $"{b.Reference} cancelled because the event was cancelled.", ev, b);
                await _email.NotifyAsync(b.Customer!, "cancelled", $"Event cancelled — {ev.Name}",
                    $"We are sorry: \"{ev.Name}\" on {ev.StartAt:dd MMM yyyy} was cancelled.\nReason: {ev.CancelReason}\n\nYour booking {b.Reference} is cancelled." +
                    (wasPaid ? " Please contact the ticket office about your payment." : ""), b.Id, ev.Id);
            }

            _activity.Log(_me.Id, "Event cancelled", $"\"{ev.Name}\" cancelled: {ev.CancelReason}. {active.Count} booking(s) cancelled.", ev);
            await _db.SaveChangesAsync();
            TempData["Success"] = $"\"{ev.Name}\" cancelled. {active.Count} booking(s) were cancelled and customers notified.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // ---------- Mark completed manually (also happens automatically after the event) ----------
        [HttpPost, ValidateAntiForgeryToken]
        [Authorize, RequirePermission(Permissions.ManageEvents)]
        public async Task<IActionResult> Complete(int id)
        {
            var ev = await _db.Events.FirstOrDefaultAsync(e => e.Id == id);
            if (ev == null) return NotFound();
            if (ev.Status != EventStatus.Published || ev.StartAt > DateTime.Now)
                return Back(id, "Only a published event that has started can be marked completed.");
            ev.Status = EventStatus.Completed;
            ev.UpdatedAt = DateTime.Now;
            _activity.Log(_me.Id, "Event completed", $"\"{ev.Name}\" marked completed.", ev);
            await _db.SaveChangesAsync();
            TempData["Success"] = $"\"{ev.Name}\" marked completed.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // ---------- Delete: only events that never had a booking ----------
        [HttpPost, ValidateAntiForgeryToken]
        [Authorize, RequirePermission(Permissions.ManageEvents)]
        public async Task<IActionResult> Delete(int id)
        {
            var ev = await _db.Events.FirstOrDefaultAsync(e => e.Id == id);
            if (ev == null) return NotFound();
            if (await _db.Bookings.AnyAsync(b => b.EventId == id))
                return Back(id, "This event has bookings, so it cannot be deleted. Cancel it instead — the history is kept.");

            _files.DeleteEventImage(ev.ImageFile);
            _activity.Log(_me.Id, "Event deleted", $"\"{ev.Name}\" ({ev.StartAt:dd MMM yyyy}) deleted.");
            _db.Events.Remove(ev);
            await _db.SaveChangesAsync();
            TempData["Success"] = $"\"{ev.Name}\" deleted.";
            return RedirectToAction(nameof(Index));
        }

        // ---------- Ticket categories across events ----------
        [Authorize, RequirePermission(Permissions.ViewEvents)]
        public async Task<IActionResult> Categories(CategoryListViewModel filter)
        {
            var q = _db.TicketCategories.Include(c => c.Event).AsQueryable();
            if (filter.EventId.HasValue) q = q.Where(c => c.EventId == filter.EventId.Value);
            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var t = $"%{filter.Search.Trim()}%";
                q = q.Where(c => EF.Functions.ILike(c.Name, t) || EF.Functions.ILike(c.Event!.Name, t));
            }
            var cats = await q.ToListAsync();
            filter.Rows = (await EventStats.CategoriesAsync(_db, cats))
                .OrderByDescending(r => r.Category.Event!.StartAt).ThenBy(r => r.Category.SortOrder).ToList();
            var events = await _db.Events.OrderByDescending(e => e.StartAt).Select(e => new { e.Id, e.Name }).ToListAsync();
            filter.Events = new SelectList(events, "Id", "Name", filter.EventId);
            return View(filter);
        }

        // =====================================================================
        // helpers
        // =====================================================================

        // Business rules for the form (spec §6.3, §6.4, §8)
        private void Validate(EventFormViewModel m, Event? existing, Dictionary<int, int> held, bool publish)
        {
            var start = m.Date.HasValue && m.StartTime.HasValue ? m.Date.Value.Date + m.StartTime.Value : (DateTime?)null;

            if (start.HasValue && start <= DateTime.Now && (existing == null || start != existing.StartAt))
                ModelState.AddModelError(nameof(m.Date), "The event must start in the future.");
            if (m.StartTime.HasValue && m.EndTime.HasValue && m.EndTime <= m.StartTime)
                ModelState.AddModelError(nameof(m.EndTime), "The end time must be after the start time.");
            if (m.Image != null)
            {
                var e = _files.ValidateImage(m.Image);
                if (e != null) ModelState.AddModelError(nameof(m.Image), e);
            }

            var rows = ActiveRows(m);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < m.Categories.Count; i++)
            {
                var r = m.Categories[i];
                if (IsEmpty(r)) continue;
                var label = string.IsNullOrWhiteSpace(r.Name) ? $"Category {i + 1}" : r.Name.Trim();
                if (string.IsNullOrWhiteSpace(r.Name)) ModelState.AddModelError($"Categories[{i}].Name", $"{label}: name is required.");
                else if (!names.Add(r.Name.Trim())) ModelState.AddModelError($"Categories[{i}].Name", $"{label}: two categories have the same name.");
                if (r.Price is null or < 0) ModelState.AddModelError($"Categories[{i}].Price", $"{label}: price must be 0 or more.");
                if (r.Quantity is null or < 1) ModelState.AddModelError($"Categories[{i}].Quantity", $"{label}: quantity must be at least 1.");
                // Cannot go below tickets already booked
                if (r.Id != 0 && r.Quantity.HasValue && held.TryGetValue(r.Id, out var h) && r.Quantity < h)
                    ModelState.AddModelError($"Categories[{i}].Quantity", $"{label}: {h} ticket(s) are already booked, so the quantity cannot be lower.");
            }

            // Removing a category that already has bookings is not allowed
            if (existing != null)
            {
                var kept = rows.Where(r => r.Id != 0).Select(r => r.Id).ToHashSet();
                foreach (var c in existing.Categories.Where(c => !kept.Contains(c.Id)))
                    if (_db.Bookings.Any(b => b.TicketCategoryId == c.Id))
                        ModelState.AddModelError(string.Empty, $"\"{c.Name}\" has booking history and cannot be removed.");
            }

            // Allocations cannot exceed capacity
            var allocated = rows.Sum(r => r.Quantity ?? 0);
            if (m.Capacity.HasValue && allocated > m.Capacity.Value)
                ModelState.AddModelError(nameof(m.Capacity), $"Ticket allocations ({allocated:N0}) exceed the event capacity ({m.Capacity:N0}).");

            // A published event with bookings cannot go back to draft (customers hold tickets)
            if (existing != null && existing.Status == EventStatus.Published && !publish && held.Values.Sum() > 0)
                ModelState.AddModelError(string.Empty, "This event has active bookings, so it cannot go back to draft. Cancel it instead.");

            if (publish && !rows.Any())
                ModelState.AddModelError(string.Empty, "Add at least one ticket category before publishing.");
        }

        private IActionResult FormAgain(EventFormViewModel m, Event? ev, Dictionary<int, int>? held = null)
        {
            m.Status = ev?.Status ?? EventStatus.Draft;
            m.ExistingImage = ev?.ImageFile;
            m.Held = held ?? new Dictionary<int, int>();
            m.Problems = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage)
                .Where(e => !string.IsNullOrWhiteSpace(e)).Distinct().ToList();
            if (!m.Categories.Any()) m.Categories.Add(new CategoryInput());
            return View("Form", m);
        }

        private static void Copy(EventFormViewModel m, Event ev)
        {
            ev.Name = m.Name!.Trim();
            ev.Description = m.Description!.Trim();
            ev.Type = m.Type!.Value;
            ev.StartAt = m.Date!.Value.Date + m.StartTime!.Value;
            ev.EndAt = m.EndTime.HasValue ? m.Date.Value.Date + m.EndTime.Value : null;
            ev.Venue = m.Venue!.Trim();
            ev.Capacity = m.Capacity!.Value;
        }

        private static bool IsEmpty(CategoryInput r) =>
            r.Id == 0 && string.IsNullOrWhiteSpace(r.Name) && r.Price == null && r.Quantity == null;

        private static List<CategoryInput> ActiveRows(EventFormViewModel m) => m.Categories.Where(r => !IsEmpty(r)).ToList();

        private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private IActionResult Back(int id, string error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Details), new { id });
        }
    }
}

using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stadium.Data;
using Stadium.Models;
using Stadium.Models.ViewModels;
using Stadium.Services;

namespace Stadium.Controllers
{
    public class HomeController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;
        private readonly SettingsService _settings;

        public HomeController(AppDbContext db, CurrentUser me, SettingsService settings)
        {
            _db = db;
            _me = me;
            _settings = settings;
        }

        // Public home: introduction + featured upcoming events
        public async Task<IActionResult> Index()
        {
            if (_me.IsInternal) return RedirectToAction(nameof(Dashboard));

            var upcoming = await EventStats.PublishedUpcomingAsync(_db);
            return View(new HomeViewModel
            {
                StadiumName = _settings.Get("StadiumName", "Stadium"),
                Tagline = _settings.Get("Tagline"),
                HeroImage = _settings.Get("HeroImage"),
                Featured = upcoming.Take(6).ToList(),
                UpcomingCount = upcoming.Count
            });
        }

        // FR 6.2: administrative dashboard (customers go to their own dashboard)
        [Authorize]
        public async Task<IActionResult> Dashboard()
        {
            if (!_me.Has(Permissions.ViewEvents)) return RedirectToAction(nameof(MyDashboard));

            var now = DateTime.Now;
            var vm = new DashboardViewModel { ShowRevenue = _me.Has(Permissions.ViewReports) };

            var events = await _db.Events.AsNoTracking().ToListAsync();
            vm.TotalEvents = events.Count(e => e.Status != EventStatus.Cancelled);
            vm.UpcomingEvents = events.Count(e => e.Status == EventStatus.Published && e.StartAt > now);
            vm.CompletedEvents = events.Count(e => e.Status == EventStatus.Completed);

            // Definitions: sold = Paid; reserved = Pending Payment; revenue = Paid only
            var paid = _db.Bookings.Where(b => b.Status == BookingStatus.Paid);
            vm.TicketsSold = await paid.SumAsync(b => (int?)b.Quantity) ?? 0;
            vm.Revenue = await paid.SumAsync(b => (decimal?)b.Total) ?? 0;
            var pending = _db.Bookings.Where(b => b.Status == BookingStatus.PendingPayment);
            vm.TicketsReserved = await pending.SumAsync(b => (int?)b.Quantity) ?? 0;
            vm.PendingAmount = await pending.SumAsync(b => (decimal?)b.Total) ?? 0;

            vm.Inventory = (await EventStats.PublishedUpcomingAsync(_db)).Take(6).ToList();
            vm.RecentBookings = await _db.Bookings.Include(b => b.Customer).Include(b => b.Event).Include(b => b.TicketCategory)
                .OrderByDescending(b => b.CreatedAt).Take(8).ToListAsync();

            // Chart 1: tickets sold (paid) by event — the 6 most recent / upcoming events with sales
            var byEvent = await _db.Bookings.Where(b => b.Status == BookingStatus.Paid)
                .GroupBy(b => new { b.EventId, b.Event!.Name, b.Event.StartAt })
                .Select(g => new { g.Key.Name, g.Key.StartAt, Qty = g.Sum(b => b.Quantity) })
                .OrderByDescending(x => x.StartAt).Take(6).ToListAsync();
            vm.SalesByEvent = byEvent.OrderBy(x => x.StartAt)
                .Select(x => new ChartSlice { Label = Short(x.Name), Value = x.Qty }).ToList();

            // Chart 2: revenue per month (last 6 months, by payment date)
            var first = new DateTime(now.Year, now.Month, 1).AddMonths(-5);
            var payments = await _db.Bookings.Where(b => b.Status == BookingStatus.Paid && b.PaidAt >= first)
                .Select(b => new { b.PaidAt, b.Total, b.Quantity }).ToListAsync();
            for (var i = 0; i < 6; i++)
            {
                var m = first.AddMonths(i);
                var inMonth = payments.Where(p => p.PaidAt!.Value.Year == m.Year && p.PaidAt.Value.Month == m.Month).ToList();
                vm.RevenueByMonth.Add(new ChartSlice { Label = m.ToString("MMM"), Amount = inMonth.Sum(p => p.Total), Value = inMonth.Sum(p => p.Quantity) });
            }

            return View(vm);
        }

        // Customer dashboard
        [Authorize]
        public async Task<IActionResult> MyDashboard()
        {
            if (!_me.IsCustomer) return RedirectToAction(nameof(Dashboard));
            var mine = await _db.Bookings.Include(b => b.Event).Include(b => b.TicketCategory)
                .Where(b => b.CustomerId == _me.Id).OrderByDescending(b => b.CreatedAt).ToListAsync();

            return View(new CustomerDashboardViewModel
            {
                UpcomingEvents = (await EventStats.PublishedUpcomingAsync(_db)).Take(3).ToList(),
                ActiveBookings = mine.Where(b => b.IsActive && b.Event!.StartAt > DateTime.Now).OrderBy(b => b.Event!.StartAt).ToList(),
                History = mine.Take(6).ToList()
            });
        }

        public IActionResult Maintenance() => View();

        public IActionResult StatusCodePage(int code) =>
            View("Error", new ErrorViewModel { StatusCode = code, RequestId = HttpContext.TraceIdentifier });

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error() =>
            View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });

        private static string Short(string name) => name.Length > 18 ? name[..17] + "…" : name;
    }

    // Shared queries for event inventory (used by several controllers)
    public static class EventStats
    {
        // Rows for a list of events: allocated, held (pending+paid), sold (paid), revenue, cheapest price
        public static async Task<List<EventRow>> RowsAsync(AppDbContext db, List<Event> events)
        {
            var ids = events.Select(e => e.Id).ToList();
            var cats = await db.TicketCategories.Where(c => ids.Contains(c.EventId)).ToListAsync();
            var sums = await db.Bookings.Where(b => ids.Contains(b.EventId))
                .GroupBy(b => new { b.EventId, b.Status })
                .Select(g => new { g.Key.EventId, g.Key.Status, Qty = g.Sum(b => b.Quantity), Amount = g.Sum(b => b.Total) })
                .ToListAsync();

            return events.Select(e =>
            {
                var c = cats.Where(x => x.EventId == e.Id).ToList();
                var s = sums.Where(x => x.EventId == e.Id).ToList();
                return new EventRow
                {
                    Event = e,
                    Allocated = c.Sum(x => x.Quantity),
                    MinPrice = c.Any() ? c.Min(x => x.Price) : null,
                    Held = s.Where(x => x.Status == BookingStatus.PendingPayment || x.Status == BookingStatus.Paid).Sum(x => x.Qty),
                    Sold = s.Where(x => x.Status == BookingStatus.Paid).Sum(x => x.Qty),
                    Revenue = s.Where(x => x.Status == BookingStatus.Paid).Sum(x => x.Amount)
                };
            }).ToList();
        }

        public static async Task<List<EventRow>> PublishedUpcomingAsync(AppDbContext db)
        {
            var now = DateTime.Now;
            var events = await db.Events.Where(e => e.Status == EventStatus.Published && e.StartAt > now)
                .OrderBy(e => e.StartAt).ToListAsync();
            return await RowsAsync(db, events);
        }

        // Category inventory for one or more events
        public static async Task<List<CategoryStat>> CategoriesAsync(AppDbContext db, IEnumerable<TicketCategory> categories)
        {
            var list = categories.ToList();
            var held = await BookingRules.HeldByCategoryAsync(db, list.Select(c => c.Id));
            var sold = await BookingRules.SoldByCategoryAsync(db, list.Select(c => c.Id));
            return list.OrderBy(c => c.SortOrder).ThenBy(c => c.Price).Select(c => new CategoryStat
            {
                Category = c,
                Held = held.GetValueOrDefault(c.Id),
                Sold = sold.GetValueOrDefault(c.Id)
            }).ToList();
        }
    }
}

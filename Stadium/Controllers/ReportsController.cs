using System.Text;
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
    // FR 6.10 Reports and analytics + audit log
    [Authorize]
    public class ReportsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly SettingsService _settings;

        public ReportsController(AppDbContext db, SettingsService settings)
        {
            _db = db;
            _settings = settings;
        }

        [RequirePermission(Permissions.ViewReports)]
        public async Task<IActionResult> Index(string? range, DateTime? from, DateTime? to, int? eventId, BookingStatus? status)
        {
            var vm = await Build(range, from, to, eventId, status);
            var events = await _db.Events.OrderByDescending(e => e.StartAt).Select(e => new { e.Id, e.Name }).ToListAsync();
            vm.Events = new SelectList(events, "Id", "Name", eventId);
            return View(vm);
        }

        // CSV of the booking report (same filters)
        [RequirePermission(Permissions.ViewReports)]
        public async Task<IActionResult> ExportCsv(string? range, DateTime? from, DateTime? to, int? eventId, BookingStatus? status)
        {
            var vm = await Build(range, from, to, eventId, status);
            var csv = new StringBuilder();
            csv.AppendLine("Reference,Date,Customer,Email,Event,Event date,Category,Quantity,Unit price,Total,Status,Channel,Payment method,Paid at");
            foreach (var b in vm.Bookings)
                csv.AppendLine(string.Join(",", Q(b.Reference), Q(b.CreatedAt.ToString("yyyy-MM-dd HH:mm")), Q(b.Customer?.FullName), Q(b.Customer?.Email),
                    Q(b.Event?.Name), Q(b.Event?.StartAt.ToString("yyyy-MM-dd")), Q(b.TicketCategory?.Name), b.Quantity,
                    b.UnitPrice.ToString("0.##"), b.Total.ToString("0.##"), Q(b.Status.DisplayName()), Q(b.Channel.DisplayName()),
                    Q(b.PaymentMethod?.DisplayName()), Q(b.PaidAt?.ToString("yyyy-MM-dd HH:mm"))));
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
            return File(bytes, "text/csv", $"stadium-bookings-{DateTime.Now:yyyyMMdd}.csv");
        }

        // Audit log
        [RequirePermission(Permissions.ViewAuditLog)]
        public async Task<IActionResult> Activity(string? search, DateTime? fromDate, DateTime? toDate)
        {
            var q = _db.ActivityLogs.Include(a => a.User).Include(a => a.Event).Include(a => a.Booking).AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = $"%{search.Trim()}%";
                q = q.Where(a => EF.Functions.ILike(a.Action, t) || (a.Details != null && EF.Functions.ILike(a.Details, t))
                                 || (a.User != null && EF.Functions.ILike(a.User.FullName, t)));
            }
            if (fromDate.HasValue) { var f = fromDate.Value.Date; q = q.Where(a => a.CreatedAt >= f); }
            if (toDate.HasValue) { var t2 = toDate.Value.Date.AddDays(1); q = q.Where(a => a.CreatedAt < t2); }
            ViewBag.Search = search;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");
            return View(await q.OrderByDescending(a => a.CreatedAt).Take(500).ToListAsync());
        }

        private async Task<ReportViewModel> Build(string? range, DateTime? from, DateTime? to, int? eventId, BookingStatus? status)
        {
            var vm = new ReportViewModel { Range = range ?? "30", EventId = eventId, Status = status };
            var today = DateTime.Today;
            DateTime start, end = today.AddDays(1);
            switch (vm.Range)
            {
                case "7": start = today.AddDays(-6); vm.RangeSummary = "Last 7 days"; break;
                case "90": start = today.AddDays(-89); vm.RangeSummary = "Last 90 days"; break;
                case "year": start = new DateTime(today.Year, 1, 1); vm.RangeSummary = "This year"; break;
                case "custom":
                    start = (from ?? today.AddDays(-29)).Date;
                    end = (to ?? today).Date.AddDays(1);
                    if (end <= start) end = start.AddDays(1);
                    vm.From = start; vm.To = end.AddDays(-1);
                    vm.RangeSummary = $"{start:dd MMM yyyy} – {end.AddDays(-1):dd MMM yyyy}";
                    break;
                default: vm.Range = "30"; start = today.AddDays(-29); vm.RangeSummary = "Last 30 days"; break;
            }

            // Bookings made in the period (by booking date)
            var q = _db.Bookings.Include(b => b.Customer).Include(b => b.Event).Include(b => b.TicketCategory)
                .Where(b => b.CreatedAt >= start && b.CreatedAt < end);
            if (eventId.HasValue) q = q.Where(b => b.EventId == eventId.Value);
            if (status.HasValue) q = q.Where(b => b.Status == status.Value);
            vm.Bookings = await q.OrderByDescending(b => b.CreatedAt).ToListAsync();

            // Event report: events taking place in the period
            var evQ = _db.Events.Where(e => e.StartAt >= start && e.StartAt < end);
            if (eventId.HasValue) evQ = _db.Events.Where(e => e.Id == eventId.Value);
            vm.EventRows = await EventStats.RowsAsync(_db, await evQ.OrderBy(e => e.StartAt).ToListAsync());

            // Charts: paid revenue per day (or per week for long ranges) and tickets sold per event
            var paid = vm.Bookings.Where(b => b.Status == BookingStatus.Paid).ToList();
            var days = (end - start).Days;
            var step = days > 62 ? 7 : 1;
            for (var d = start; d < end; d = d.AddDays(step))
            {
                var next = d.AddDays(step);
                var inSlot = paid.Where(b => (b.PaidAt ?? b.CreatedAt) >= d && (b.PaidAt ?? b.CreatedAt) < next).ToList();
                vm.RevenueByDay.Add(new ChartSlice { Label = d.ToString(step == 7 ? "dd MMM" : "dd/MM"), Amount = inSlot.Sum(b => b.Total), Value = inSlot.Sum(b => b.Quantity) });
            }
            vm.SalesByEvent = paid.GroupBy(b => b.Event!.Name)
                .Select(g => new ChartSlice { Label = g.Key.Length > 18 ? g.Key[..17] + "…" : g.Key, Value = g.Sum(b => b.Quantity) })
                .OrderByDescending(s => s.Value).Take(8).ToList();
            return vm;
        }

        private static string Q(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
    }
}

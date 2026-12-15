using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stadium.Data;
using Stadium.Services;

namespace Stadium.Controllers
{
    // In-app notifications: booking received, payment recorded, cancellations, event changes
    [Authorize]
    public class NotificationsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly CurrentUser _me;

        public NotificationsController(AppDbContext db, CurrentUser me)
        {
            _db = db;
            _me = me;
        }

        public async Task<IActionResult> Index() =>
            View(await _db.Notifications.Where(n => n.UserId == _me.Id).OrderByDescending(n => n.CreatedAt).Take(150).ToListAsync());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Open(int id)
        {
            var n = await _db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == _me.Id);
            if (n == null) return NotFound();
            n.IsRead = true;
            await _db.SaveChangesAsync();
            if (n.BookingId.HasValue) return RedirectToAction("Details", "Bookings", new { id = n.BookingId.Value });
            if (n.EventId.HasValue) return RedirectToAction(_me.IsCustomer ? "Show" : "Details", "Events", new { id = n.EventId.Value });
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllRead()
        {
            var unread = await _db.Notifications.Where(n => n.UserId == _me.Id && !n.IsRead).ToListAsync();
            unread.ForEach(n => n.IsRead = true);
            await _db.SaveChangesAsync();
            TempData["Success"] = "All notifications marked as read.";
            return RedirectToAction(nameof(Index));
        }
    }
}

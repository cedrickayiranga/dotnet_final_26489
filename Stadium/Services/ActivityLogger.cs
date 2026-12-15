using Stadium.Data;
using Stadium.Models;

namespace Stadium.Services
{
    // Audit trail: who did what and when. Caller saves changes.
    public class ActivityLogger
    {
        private readonly AppDbContext _db;

        public ActivityLogger(AppDbContext db)
        {
            _db = db;
        }

        public void Log(int? userId, string action, string details, Event? ev = null, Booking? booking = null)
        {
            _db.ActivityLogs.Add(new ActivityLog
            {
                UserId = userId == 0 ? null : userId,
                Event = ev,
                Booking = booking,
                Action = action,
                Details = details.Length > 500 ? details[..500] : details,
                CreatedAt = DateTime.Now
            });
        }
    }
}

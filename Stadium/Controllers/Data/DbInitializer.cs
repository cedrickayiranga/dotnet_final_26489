using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Stadium.Models;

namespace Stadium.Data
{
    // Creates the "stadium" schema + tables in auca1 and adds realistic demo data.
    public static class DbInitializer
    {
        public const string DefaultPassword = "Pass@123";

        // Increase when the models change, so an old development schema is rebuilt
        public const string SchemaVersion = "1";

        public static void Initialize(AppDbContext db, bool isDevelopment, ILogger logger)
        {
            var creator = db.Database.GetService<IRelationalDatabaseCreator>();
            if (!creator.Exists())
                creator.Create();   // creates database auca1 if it is missing

            // Do our tables exist already? (Other projects' tables in auca1 are ignored.)
            bool tablesExist;
            string? version = null;
            try
            {
                version = db.AppSettings.Where(s => s.Key == "SchemaVersion").Select(s => s.Value).FirstOrDefault();
                tablesExist = true;
            }
            catch
            {
                tablesExist = false;
            }

            if (tablesExist && version != SchemaVersion && db.Users.Any())
            {
                if (!isDevelopment)
                    throw new InvalidOperationException("The 'stadium' schema in auca1 is from an older version. Drop the schema and restart.");
                logger.LogWarning("Old Stadium schema found. Rebuilding schema '{Schema}' (development only).", AppDbContext.Schema);
                db.Database.ExecuteSqlRaw($"DROP SCHEMA IF EXISTS {AppDbContext.Schema} CASCADE");
                tablesExist = false;
            }

            if (!tablesExist)
                creator.CreateTables();   // creates schema "stadium" and every table

            if (!db.Users.Any())
                Seed(db);
        }

        private static void Seed(AppDbContext db)
        {
            var now = DateTime.Now;
            var today = DateTime.Today;

            // ---------- Settings ----------
            var settings = new Dictionary<string, string>
            {
                ["SchemaVersion"] = SchemaVersion,
                ["StadiumName"] = "Kigali National Stadium",
                ["DefaultVenue"] = "Kigali National Stadium, Remera",
                ["Tagline"] = "Matches, concerts and events — book your seat in minutes.",
                ["Currency"] = "RWF",
                ["BookingExpiryHours"] = "48",
                ["CancelDeadlineHours"] = "24",
                ["MaxTicketsPerBooking"] = "10",
                ["AllowDemoPayment"] = "true",
                ["AccentColor"] = "#0b7a6e",
                ["Density"] = "comfortable",
                ["MinPasswordLength"] = "8",
                ["SessionHours"] = "8",
                ["LockoutAttempts"] = "5",
                ["AllowRegistration"] = "true",
                ["RequireEmailVerification"] = "false",
                ["MaintenanceMode"] = "false",
                ["SmtpEnabled"] = "false",
                ["SmtpHost"] = "smtp.gmail.com",
                ["SmtpPort"] = "587",
                ["SmtpUser"] = "",
                ["SmtpPassword"] = "",
                ["SmtpFrom"] = "tickets@stadium.local",
                ["SupportEmail"] = "tickets@stadium.local",
                ["SupportPhone"] = "+250 788 100 200",
                ["SupportPhone2"] = ""
            };
            foreach (var s in settings)
                db.AppSettings.Add(new AppSetting { Key = s.Key, Value = s.Value });

            // ---------- Accounts ----------
            var hasher = new PasswordHasher<User>();
            User Make(string name, string email, string role, string? phone = null, string? job = null, string? dept = null, int daysAgo = 120)
            {
                var u = new User
                {
                    FullName = name, Email = email, Role = role, Phone = phone, JobTitle = job, Department = dept,
                    AccountStatus = AccountStatus.Active, IsActive = true,
                    CreatedAt = now.AddDays(-daysAgo), UpdatedAt = now.AddDays(-daysAgo)
                };
                u.PasswordHash = hasher.HashPassword(u, DefaultPassword);
                return u;
            }

            var admin = Make("Stadium Administrator", "admin@gmail.com", Roles.Administrator, "0788000001", "Stadium Manager", "Management");
            var staff = Make("Jean Mugisha", "staff@gmail.com", Roles.Staff, "0788000002", "Ticket Officer", "Ticket Office");
            var staff2 = Make("Aline Uwimana", "staff2@gmail.com", Roles.Staff, "0788000003", "Customer Service Agent", "Customer Service");
            var inactiveStaff = Make("Patrick Nkurunziza", "former.staff@gmail.com", Roles.Staff, "0788000004", "Steward", "Operations");
            inactiveStaff.IsActive = false;

            var customer = Make("Eric Habimana", "customer@gmail.com", Roles.Customer, "0788123456", daysAgo: 90);
            var c2 = Make("Diane Ingabire", "diane@gmail.com", Roles.Customer, "0788234567", daysAgo: 75);
            var c3 = Make("Olivier Niyonzima", "olivier@gmail.com", Roles.Customer, "0788345678", daysAgo: 60);
            var c4 = Make("Grace Mukamana", "grace@gmail.com", Roles.Customer, "0788456789", daysAgo: 40);
            var c5 = Make("Kevin Mutabazi", "kevin@gmail.com", Roles.Customer, "0788567890", daysAgo: 20);
            var customers = new[] { customer, c2, c3, c4, c5 };

            db.Users.AddRange(admin, staff, staff2, inactiveStaff);
            db.Users.AddRange(customers);

            // Staff 2 may also view reports (example of a per-user permission)
            db.SaveChanges();
            db.UserPermissions.Add(new UserPermission { UserId = staff2.Id, Permission = Permissions.ViewReports, Granted = true });

            // ---------- Events ----------
            const string venue = "Kigali National Stadium, Remera";
            Event E(string name, EventType type, DateTime start, int hours, int capacity, EventStatus status, string description)
                => new()
                {
                    Name = name, Type = type, StartAt = start, EndAt = start.AddHours(hours), Venue = venue,
                    Capacity = capacity, Status = status, Description = description, CreatedById = admin.Id,
                    CreatedAt = start.AddDays(-45) < now ? start.AddDays(-45) : now.AddDays(-5),
                    UpdatedAt = now.AddDays(-2)
                };

            var pastMatch = E("Kigali Derby — Lions FC vs Eagles FC", EventType.Football, today.AddDays(-75).AddHours(15), 2, 5000, EventStatus.Completed,
                "The season's biggest derby. Gates open two hours before kick-off.");
            var pastConcert = E("Rwanda Music Night", EventType.Concert, today.AddDays(-40).AddHours(18), 5, 3000, EventStatus.Completed,
                "An evening with the country's top artists on the main stage.");
            var pastBasket = E("National Basketball Final", EventType.Basketball, today.AddDays(-12).AddHours(17), 3, 2000, EventStatus.Completed,
                "The two best teams of the season meet in the final.");
            var upcomingMatch = E("Continental Qualifier — Rwanda vs Visitors XI", EventType.Football, today.AddDays(9).AddHours(15), 2, 8000, EventStatus.Published,
                "International qualifier. Arrive early: security checks at all gates.");
            var upcomingAthletics = E("Kigali Athletics Open", EventType.Athletics, today.AddDays(18).AddHours(9), 8, 2500, EventStatus.Published,
                "Track and field day with schools and clubs from across the country.");
            var upcomingConcert = E("Stadium Live: Summer Concert", EventType.Concert, today.AddDays(30).AddHours(19), 4, 6000, EventStatus.Published,
                "Open-air concert with food stalls and fan zone.");
            var draft = E("Volleyball Cup Semi-finals", EventType.Volleyball, today.AddDays(45).AddHours(14), 4, 1500, EventStatus.Draft,
                "Draft — ticket prices still being finalised.");
            var cancelled = E("Business & Sport Conference", EventType.Conference, today.AddDays(21).AddHours(9), 7, 800, EventStatus.Cancelled,
                "Cancelled by the organiser.");
            cancelled.CancelReason = "The organiser postponed the conference to next year.";

            var events = new[] { pastMatch, pastConcert, pastBasket, upcomingMatch, upcomingAthletics, upcomingConcert, draft, cancelled };
            db.Events.AddRange(events);
            db.SaveChanges();

            // ---------- Ticket categories ----------
            TicketCategory C(Event e, string name, decimal price, int qty, int order, string? desc = null) =>
                new() { EventId = e.Id, Name = name, Price = price, Quantity = qty, SortOrder = order, Description = desc, CreatedAt = e.CreatedAt, UpdatedAt = e.CreatedAt };

            var cats = new List<TicketCategory>
            {
                C(pastMatch, "Standard", 2000, 4000, 1, "Open stands"), C(pastMatch, "Premium", 5000, 800, 2, "Covered stand"), C(pastMatch, "VIP", 20000, 200, 3, "VIP lounge"),
                C(pastConcert, "Standard", 5000, 2500, 1), C(pastConcert, "VIP", 25000, 500, 2, "Front area + lounge"),
                C(pastBasket, "Standard", 3000, 1700, 1), C(pastBasket, "Courtside", 15000, 300, 2),
                C(upcomingMatch, "Standard", 3000, 6000, 1, "Open stands"), C(upcomingMatch, "Premium", 8000, 1600, 2, "Covered stand"), C(upcomingMatch, "VIP", 30000, 400, 3, "VIP lounge, parking"),
                C(upcomingAthletics, "General", 1000, 2300, 1), C(upcomingAthletics, "Family pass (4)", 3000, 200, 2, "Admits four people"),
                C(upcomingConcert, "Standard", 7000, 4500, 1), C(upcomingConcert, "Golden Circle", 20000, 1200, 2, "Standing area close to the stage"), C(upcomingConcert, "VIP", 50000, 300, 3, "Lounge, drinks included"),
                C(draft, "Standard", 2000, 1200, 1),
                C(cancelled, "Delegate", 15000, 800, 1)
            };
            db.TicketCategories.AddRange(cats);
            db.SaveChanges();

            TicketCategory Cat(Event e, string name) => cats.First(c => c.EventId == e.Id && c.Name == name);

            // ---------- Bookings ----------
            var rnd = new Random(7);
            var refs = new HashSet<string>();
            string Ref()
            {
                const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
                string r;
                do { r = "BK-" + new string(Enumerable.Range(0, 6).Select(_ => alphabet[rnd.Next(alphabet.Length)]).ToArray()); }
                while (!refs.Add(r));
                return r;
            }

            var bookings = new List<Booking>();
            void Book(User cust, Event e, string category, int qty, BookingStatus status, DateTime created, BookingChannel channel = BookingChannel.Online, User? by = null, PaymentMethod method = PaymentMethod.MobileMoney)
            {
                var cat = Cat(e, category);
                var b = new Booking
                {
                    Reference = Ref(), CustomerId = cust.Id, EventId = e.Id, TicketCategoryId = cat.Id, Quantity = qty,
                    UnitPrice = cat.Price, Total = cat.Price * qty, Status = status, Channel = channel,
                    CreatedById = (by ?? cust).Id, CreatedAt = created, UpdatedAt = created,
                    ExpiresAt = created.AddHours(48) < e.StartAt ? created.AddHours(48) : e.StartAt
                };
                if (status == BookingStatus.Paid)
                {
                    b.PaymentMethod = method; b.PaidAt = created.AddHours(3); b.PaidById = staff.Id;
                    b.PaymentReference = method == PaymentMethod.MobileMoney ? "MM" + rnd.Next(100000, 999999) : null;
                    b.UpdatedAt = b.PaidAt.Value;
                }
                if (status == BookingStatus.Cancelled)
                {
                    b.CancelledAt = created.AddDays(1); b.CancelledById = cust.Id; b.CancelReason = "Cannot attend any more.";
                    b.UpdatedAt = b.CancelledAt.Value;
                }
                bookings.Add(b);
            }

            // Past events (revenue history over several months)
            foreach (var (cust, i) in customers.Select((c, i) => (c, i)))
            {
                Book(cust, pastMatch, i % 3 == 0 ? "VIP" : "Standard", 2 + i % 3, BookingStatus.Paid, pastMatch.StartAt.AddDays(-20 + i));
                Book(cust, pastConcert, i % 2 == 0 ? "VIP" : "Standard", 1 + i % 2, BookingStatus.Paid, pastConcert.StartAt.AddDays(-15 + i));
            }
            Book(c2, pastMatch, "Premium", 4, BookingStatus.Paid, pastMatch.StartAt.AddDays(-3), BookingChannel.Counter, staff, PaymentMethod.Cash);
            Book(c3, pastConcert, "Standard", 2, BookingStatus.Cancelled, pastConcert.StartAt.AddDays(-9));
            Book(c4, pastBasket, "Courtside", 2, BookingStatus.Paid, pastBasket.StartAt.AddDays(-6));
            Book(c5, pastBasket, "Standard", 3, BookingStatus.Paid, pastBasket.StartAt.AddDays(-4), BookingChannel.Counter, staff2, PaymentMethod.Cash);
            Book(customer, pastBasket, "Standard", 2, BookingStatus.Expired, pastBasket.StartAt.AddDays(-8));

            // Upcoming events (mixed statuses)
            Book(customer, upcomingMatch, "Premium", 2, BookingStatus.Paid, now.AddDays(-6));
            Book(customer, upcomingConcert, "Golden Circle", 2, BookingStatus.PendingPayment, now.AddHours(-5));
            Book(c2, upcomingMatch, "Standard", 5, BookingStatus.Paid, now.AddDays(-4), BookingChannel.Counter, staff, PaymentMethod.Cash);
            Book(c3, upcomingMatch, "VIP", 2, BookingStatus.PendingPayment, now.AddHours(-20));
            Book(c4, upcomingAthletics, "Family pass (4)", 1, BookingStatus.Paid, now.AddDays(-3));
            Book(c5, upcomingConcert, "VIP", 2, BookingStatus.Paid, now.AddDays(-2), BookingChannel.Counter, staff2, PaymentMethod.Card);
            Book(c3, upcomingAthletics, "General", 4, BookingStatus.Cancelled, now.AddDays(-5));
            Book(c2, upcomingConcert, "Standard", 3, BookingStatus.PendingPayment, now.AddHours(-2));

            // Bookings for the cancelled event were cancelled with it
            Book(c4, cancelled, "Delegate", 1, BookingStatus.Cancelled, now.AddDays(-10));
            bookings[^1].CancelReason = "Event cancelled: " + cancelled.CancelReason;
            bookings[^1].CancelledById = admin.Id;

            db.Bookings.AddRange(bookings);
            db.SaveChanges();

            // ---------- Audit trail + notifications ----------
            foreach (var e in events)
                db.ActivityLogs.Add(new ActivityLog { UserId = admin.Id, EventId = e.Id, Action = "Event created", Details = $"\"{e.Name}\" created.", CreatedAt = e.CreatedAt });
            foreach (var b in bookings)
            {
                db.ActivityLogs.Add(new ActivityLog { UserId = b.CreatedById, EventId = b.EventId, BookingId = b.Id, Action = "Booking created",
                    Details = $"{b.Reference}: {b.Quantity} ticket(s), {b.Total:N0} RWF.", CreatedAt = b.CreatedAt });
                if (b.Status == BookingStatus.Paid)
                    db.ActivityLogs.Add(new ActivityLog { UserId = b.PaidById, EventId = b.EventId, BookingId = b.Id, Action = "Payment recorded",
                        Details = $"{b.Reference} marked paid ({b.PaymentMethod}).", CreatedAt = b.PaidAt ?? b.CreatedAt });
                if (b.Status == BookingStatus.Cancelled)
                    db.ActivityLogs.Add(new ActivityLog { UserId = b.CancelledById, EventId = b.EventId, BookingId = b.Id, Action = "Booking cancelled",
                        Details = $"{b.Reference} cancelled: {b.CancelReason}", CreatedAt = b.CancelledAt ?? b.CreatedAt });
            }
            db.ActivityLogs.Add(new ActivityLog { UserId = admin.Id, EventId = cancelled.Id, Action = "Event cancelled", Details = cancelled.CancelReason, CreatedAt = now.AddDays(-8) });

            var mine = bookings.Where(b => b.CustomerId == customer.Id && b.Status == BookingStatus.Paid && b.EventId == upcomingMatch.Id).First();
            db.Notifications.Add(new Notification { UserId = customer.Id, BookingId = mine.Id, Type = "payment", Subject = $"Payment received — {mine.Reference}",
                Body = $"Your payment for {upcomingMatch.Name} was recorded. Show your booking reference {mine.Reference} at the gate.", CreatedAt = now.AddDays(-6).AddHours(3) });

            db.SaveChanges();
        }
    }
}

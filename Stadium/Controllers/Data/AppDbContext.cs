using Microsoft.EntityFrameworkCore;
using Stadium.Models;

namespace Stadium.Data
{
    // Connects the models to PostgreSQL database "auca1".
    // All Stadium tables live in their own schema "stadium", so they never clash with other projects in auca1.
    public class AppDbContext : DbContext
    {
        public const string Schema = "stadium";

        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<User> Users => Set<User>();
        public DbSet<UserPermission> UserPermissions => Set<UserPermission>();
        public DbSet<Event> Events => Set<Event>();
        public DbSet<TicketCategory> TicketCategories => Set<TicketCategory>();
        public DbSet<Booking> Bookings => Set<Booking>();
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
        public DbSet<AppSetting> AppSettings => Set<AppSetting>();

        protected override void OnModelCreating(ModelBuilder b)
        {
            base.OnModelCreating(b);
            b.HasDefaultSchema(Schema);

            // No duplicate accounts
            b.Entity<User>().HasIndex(u => u.Email).IsUnique();

            b.Entity<UserPermission>().HasIndex(p => new { p.UserId, p.Permission }).IsUnique();
            b.Entity<UserPermission>().HasOne(p => p.User).WithMany(u => u.PermissionOverrides)
                .HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);

            // Events
            b.Entity<Event>().HasIndex(e => new { e.Status, e.StartAt });
            b.Entity<Event>().HasOne(e => e.CreatedBy).WithMany()
                .HasForeignKey(e => e.CreatedById).OnDelete(DeleteBehavior.SetNull);

            // Ticket categories belong to one event; names are unique inside an event
            b.Entity<TicketCategory>().HasIndex(c => new { c.EventId, c.Name }).IsUnique();
            b.Entity<TicketCategory>().HasOne(c => c.Event).WithMany(e => e.Categories)
                .HasForeignKey(c => c.EventId).OnDelete(DeleteBehavior.Cascade);

            // Bookings keep history: an event, category or customer with bookings cannot be deleted
            b.Entity<Booking>().HasIndex(x => x.Reference).IsUnique();
            b.Entity<Booking>().HasIndex(x => new { x.TicketCategoryId, x.Status });
            b.Entity<Booking>().HasOne(x => x.Customer).WithMany(u => u.Bookings)
                .HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            b.Entity<Booking>().HasOne(x => x.Event).WithMany(e => e.Bookings)
                .HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
            b.Entity<Booking>().HasOne(x => x.TicketCategory).WithMany(c => c.Bookings)
                .HasForeignKey(x => x.TicketCategoryId).OnDelete(DeleteBehavior.Restrict);
            b.Entity<Booking>().HasOne(x => x.PaidBy).WithMany()
                .HasForeignKey(x => x.PaidById).OnDelete(DeleteBehavior.SetNull);
            b.Entity<Booking>().HasOne(x => x.CancelledBy).WithMany()
                .HasForeignKey(x => x.CancelledById).OnDelete(DeleteBehavior.SetNull);
            b.Entity<Booking>().HasOne(x => x.CreatedBy).WithMany()
                .HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.SetNull);

            b.Entity<Notification>().HasOne(n => n.User).WithMany()
                .HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);

            // The audit trail survives deletes
            b.Entity<ActivityLog>().HasOne(a => a.User).WithMany()
                .HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.SetNull);
            b.Entity<ActivityLog>().HasOne(a => a.Event).WithMany()
                .HasForeignKey(a => a.EventId).OnDelete(DeleteBehavior.SetNull);
            b.Entity<ActivityLog>().HasOne(a => a.Booking).WithMany()
                .HasForeignKey(a => a.BookingId).OnDelete(DeleteBehavior.SetNull);
        }
    }
}

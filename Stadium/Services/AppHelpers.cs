using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Stadium.Models;

namespace Stadium.Services
{
    public static class EnumExtensions
    {
        public static string DisplayName(this Enum value)
        {
            var member = value.GetType().GetMember(value.ToString()).FirstOrDefault();
            return member?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? value.ToString();
        }

        // One colour per status, used everywhere
        public static string Tone(this EventStatus s) => s switch
        {
            EventStatus.Draft => "neutral",
            EventStatus.Published => "accent",
            EventStatus.Cancelled => "danger",
            _ => "info"          // Completed
        };

        public static string Tone(this BookingStatus s) => s switch
        {
            BookingStatus.PendingPayment => "warning",
            BookingStatus.Paid => "success",
            BookingStatus.Cancelled => "danger",
            _ => "grey"          // Expired
        };

        public static string Icon(this EventType t) => t switch
        {
            EventType.Football => "trophy",
            EventType.Basketball => "circle-dot",
            EventType.Volleyball => "circle",
            EventType.Athletics => "timer",
            EventType.Concert => "music",
            EventType.Conference => "presentation",
            _ => "ticket"
        };
    }

    public static class UiHelpers
    {
        public static string Initials(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "?";
            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return (parts[0][..1] + (parts.Length > 1 ? parts[^1][..1] : "")).ToUpper();
        }

        public static string Money(decimal amount, string currency = "RWF") => $"{amount:N0} {currency}";

        public static string TimeAgo(DateTime date)
        {
            var span = DateTime.Now - date;
            if (span.TotalMinutes < 1) return "just now";
            if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} min ago";
            if (span.TotalDays < 1) return $"{(int)span.TotalHours} h ago";
            if (span.TotalDays < 30) return $"{(int)span.TotalDays} d ago";
            return date.ToString("dd MMM yyyy");
        }

        public static string RoleTone(string role) => role switch
        {
            Roles.Administrator => "danger",
            Roles.Staff => "info",
            _ => "neutral"
        };

        public static int Percent(int part, int whole) => whole <= 0 ? 0 : (int)Math.Round(part * 100.0 / whole);
    }
}

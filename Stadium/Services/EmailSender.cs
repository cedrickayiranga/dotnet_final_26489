using System.Net;
using System.Net.Mail;
using Stadium.Data;
using Stadium.Models;

namespace Stadium.Services
{
    public interface IEmailSender
    {
        // Saves an in-app notification and, if SMTP is on, also sends an email. Caller saves changes.
        Task NotifyAsync(User to, string type, string subject, string body, int? bookingId = null, int? eventId = null);

        // Sends an email now (codes, test email). Returns an error message or null.
        Task<string?> SendNowAsync(string toEmail, string subject, string body);
    }

    public class EmailSender : IEmailSender
    {
        private readonly AppDbContext _db;
        private readonly SettingsService _settings;
        private readonly ILogger<EmailSender> _logger;

        public EmailSender(AppDbContext db, SettingsService settings, ILogger<EmailSender> logger)
        {
            _db = db;
            _settings = settings;
            _logger = logger;
        }

        private bool Enabled => _settings.GetBool("SmtpEnabled");

        public async Task NotifyAsync(User to, string type, string subject, string body, int? bookingId = null, int? eventId = null)
        {
            var n = new Notification
            {
                UserId = to.Id, BookingId = bookingId, EventId = eventId, Type = type,
                Subject = subject.Length > 200 ? subject[..200] : subject,
                Body = body.Length > 2000 ? body[..2000] : body,
                CreatedAt = DateTime.Now
            };
            if (Enabled)
                n.EmailSent = await SendNowAsync(to.Email, subject, body) == null;
            _db.Notifications.Add(n);
        }

        public async Task<string?> SendNowAsync(string toEmail, string subject, string body)
        {
            if (!Enabled) return "Email sending is switched off (Settings → Email).";
            try
            {
                using var client = new SmtpClient(_settings.Get("SmtpHost"), _settings.GetInt("SmtpPort", 587))
                {
                    EnableSsl = true,
                    Credentials = new NetworkCredential(_settings.Get("SmtpUser"), _settings.Get("SmtpPassword"))
                };
                using var message = new MailMessage
                {
                    From = new MailAddress(_settings.Get("SmtpFrom", "tickets@stadium.local"), _settings.Get("StadiumName", "Stadium")),
                    Subject = subject,
                    Body = body
                };
                message.To.Add(toEmail);
                await client.SendMailAsync(message);
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Email to {Email} failed.", toEmail);
                return ex.Message;
            }
        }
    }
}

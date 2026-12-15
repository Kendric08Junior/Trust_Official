using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace TRUST.Services
{
    // Sends emails through SMTP (Gmail while testing, Brevo or similar later).
    // The settings come from appsettings.json ("Email" section); the password
    // comes from User Secrets ("Email:Password") so it is never saved in the project.
    public class EmailService
    {
        private readonly IConfiguration _config;
        private readonly ILogger<EmailService> _log;

        public EmailService(IConfiguration config, ILogger<EmailService> log)
        {
            _config = config;
            _log = log;
        }

        // Never throws, so a failed email can never break chatting.
        // Returns true only if the email was handed to the mail server.
        public async Task<bool> SendAsync(string toEmail, string subject, string html)
        {
            try
            {
                var host = _config["Email:Host"];
                var user = _config["Email:User"];
                var password = _config["Email:Password"];
                var from = _config["Email:From"];

                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user) ||
                    string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(from))
                {
                    _log.LogWarning("Email settings are incomplete (Host, User, Password and From are all needed).");
                    return false;
                }

                var msg = new MimeMessage();
                msg.From.Add(new MailboxAddress(_config["Email:FromName"] ?? "TRUSTMarket", from));
                msg.To.Add(MailboxAddress.Parse(toEmail));
                msg.Subject = subject;
                msg.Body = new BodyBuilder { HtmlBody = html }.ToMessageBody();

                using var smtp = new SmtpClient();
                await smtp.ConnectAsync(host, int.Parse(_config["Email:Port"] ?? "587"),
                                        SecureSocketOptions.StartTls);
                await smtp.AuthenticateAsync(user, password);
                await smtp.SendAsync(msg);
                await smtp.DisconnectAsync(true);
                return true;
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Email to {To} failed", toEmail);
                return false;
            }
        }
    }
}
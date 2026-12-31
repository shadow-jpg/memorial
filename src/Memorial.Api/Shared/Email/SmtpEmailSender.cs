using System.Net;
using System.Net.Mail;

namespace Memorial.Api.Shared.Email;

public sealed class SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(
        string toEmail,
        string subject,
        string plainTextBody,
        CancellationToken cancellationToken = default)
    {
        var host = configuration["Email:SmtpHost"];
        if (string.IsNullOrWhiteSpace(host))
        {
            logger.LogError("SMTP email delivery is not configured.");
            throw new InvalidOperationException("Email:SmtpHost must be configured in Production.");
        }

        var fromAddress = configuration["Email:FromAddress"];
        if (string.IsNullOrWhiteSpace(fromAddress))
        {
            logger.LogError("SMTP sender address is not configured.");
            throw new InvalidOperationException("Email:FromAddress must be configured in Production.");
        }

        try
        {
            using var message = new MailMessage(fromAddress, toEmail, subject, plainTextBody);
            using var client = new SmtpClient(host, configuration.GetValue("Email:Port", 587))
            {
                EnableSsl = configuration.GetValue("Email:EnableSsl", true)
            };
            var username = configuration["Email:Username"];
            if (!string.IsNullOrWhiteSpace(username))
            {
                client.Credentials = new NetworkCredential(username, configuration["Email:Password"]);
            }

            await client.SendMailAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is SmtpException or InvalidOperationException)
        {
            logger.LogError(exception, "SMTP email delivery failed.");
            throw;
        }
    }
}

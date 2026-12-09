using System.Net;
using System.Net.Mail;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

public sealed class SmtpEmailService(
    IConfiguration config,
    ILogger<SmtpEmailService> logger) : IEmailService
{
    public async Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
    {
        var host = config["Smtp:Host"];
        var from = config["Smtp:Sender"] ?? config["Smtp:From"] ?? "no-reply@mdms.local";

        if (string.IsNullOrWhiteSpace(host))
        {
            logger.LogError("SMTP host is not configured; email delivery to {Recipient} was not attempted.", toEmail);
            throw new InvalidOperationException("SMTP is not configured. Set Smtp:Host and the related SMTP settings before sending email.");
        }

        var port = int.TryParse(config["Smtp:Port"], out var p) ? p : 587;
        var username = config["Smtp:Username"];
        var password = config["Smtp:Password"];
        var enableSsl = bool.TryParse(config["Smtp:EnableSsl"], out var ssl)
            ? ssl
            : (port != 25 && port != 2525);

        using var client = new SmtpClient(host, port)
        {
            DeliveryMethod = SmtpDeliveryMethod.Network,
            EnableSsl = enableSsl,
            UseDefaultCredentials = false,
            Timeout = 10000
        };

        if (!string.IsNullOrWhiteSpace(username))
            client.Credentials = new NetworkCredential(username, password);

        using var message = new MailMessage(from, toEmail, subject, htmlBody)
        {
            IsBodyHtml = true
        };

        try
        {
            logger.LogInformation("Sending SMTP HTML email '{Subject}' to {Recipient} via {Host}:{Port} (EnableSsl={EnableSsl}).",
                subject, toEmail, host, port, enableSsl);
            await client.SendMailAsync(message, ct);
            logger.LogInformation("SMTP HTML email '{Subject}' sent to {Recipient}.", subject, toEmail);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SMTP HTML email '{Subject}' failed for {Recipient} via {Host}:{Port} (EnableSsl={EnableSsl}).",
                subject, toEmail, host, port, enableSsl);
            throw;
        }
    }
}

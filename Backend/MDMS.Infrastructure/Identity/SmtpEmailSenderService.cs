using System.Net;
using System.Net.Mail;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Identity;

public sealed class SmtpEmailSenderService(
    IConfiguration config,
    ILogger<SmtpEmailSenderService> logger) : IEmailSenderService
{
    public Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetLink, CancellationToken ct = default) =>
        SendAsync(toEmail, "MDMS Password Reset Request",
            $"Hello {fullName},\n\nUse the single-use link below to reset your MDMS password (valid for 30 minutes):\n{resetLink}\n\nIf you did not request this, ignore this email.", ct);

    public Task SendAccountSetupEmailAsync(string toEmail, string fullName, string setupLink, CancellationToken ct = default) =>
        SendAsync(toEmail, "Welcome to MDMS — Complete Your Account Setup",
            $"Hello {fullName},\n\nYour MDMS account has been provisioned. Set your password using this secure setup link:\n{setupLink}", ct);

    public Task SendWelcomeEmailAsync(string toEmail, string fullName, string loginUrl, string? zoneId, CancellationToken ct = default) =>
        SendAsync(toEmail, "Welcome to MDMS — Your Account Is Ready",
            $"Hello {fullName},\n\nYour MDMS account has been registered" +
            (string.IsNullOrWhiteSpace(zoneId) ? "" : $" for zone {zoneId}") +
            $".\nSign in with your registered email ({toEmail}) at:\n{loginUrl}", ct);

    public Task SendPasswordChangedEmailAsync(string toEmail, string fullName, DateTime changedAtUtc, CancellationToken ct = default) =>
        SendAsync(toEmail, "MDMS Security Notice — Password Updated",
            $"Hello {fullName},\n\nYour MDMS account password was updated via Profile Security Settings on {changedAtUtc:yyyy-MM-dd HH:mm:ss} UTC.\n\nIf you did not initiate this change, please reset your password immediately or contact your administrator.", ct);

    private async Task SendAsync(string toEmail, string subject, string body, CancellationToken ct)
    {
        var host = config["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            // Never log tokens/links in plaintext!
            logger.LogInformation("SMTP host not configured; simulated email dispatch to {Email} with subject '{Subject}'.", toEmail, subject);
            return;
        }

        var port = int.TryParse(config["Smtp:Port"], out var p) ? p : 587;
        var sender = config["Smtp:Sender"] ?? config["Smtp:From"] ?? "noreply@mdms.local";
        var user = config["Smtp:Username"];
        var pass = config["Smtp:Password"];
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

        if (!string.IsNullOrWhiteSpace(user))
            client.Credentials = new NetworkCredential(user, pass);

        using var mail = new MailMessage(sender, toEmail, subject, body);
        try
        {
            logger.LogInformation("Sending SMTP email '{Subject}' to {Email} via {Host}:{Port} (EnableSsl={EnableSsl}, Sender={Sender}).",
                subject, toEmail, host, port, enableSsl, sender);
            await client.SendMailAsync(mail, ct);
            logger.LogInformation("SMTP email '{Subject}' sent to {Email} via {Host}:{Port}.", subject, toEmail, host, port);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "SMTP email '{Subject}' failed for {Email} via {Host}:{Port} (EnableSsl={EnableSsl}).",
                subject, toEmail, host, port, enableSsl);
            throw;
        }
    }
}

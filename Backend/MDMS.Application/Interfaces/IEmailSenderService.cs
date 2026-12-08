namespace MDMS.Application.Interfaces;

public interface IEmailSenderService
{
    Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetLink, CancellationToken ct = default);
    Task SendAccountSetupEmailAsync(string toEmail, string fullName, string setupLink, CancellationToken ct = default);
    Task SendWelcomeEmailAsync(string toEmail, string fullName, string loginUrl, string? zoneId, CancellationToken ct = default);
    Task SendPasswordChangedEmailAsync(string toEmail, string fullName, DateTime changedAtUtc, CancellationToken ct = default);
}

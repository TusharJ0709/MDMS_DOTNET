using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

public sealed class OperationsCommandService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    ICurrentUserContext currentUser,
    ZoneScopeResolver zoneScope,
    IEmailSenderService emailSender,
    IAuditLogger auditLogger,
    ILogger<OperationsCommandService> logger) : IOperationsCommandService
{
    private static readonly HashSet<string> AllowedAlertStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Open", "Acknowledged", "Resolved"
    };

    public async Task<EntityCommandResultDto> UpdateAlertStatusAsync(string alertId, string status, CancellationToken ct = default)
    {
        var trimmedStatus = status?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(alertId) || !AllowedAlertStatuses.Contains(trimmedStatus))
            return new EntityCommandResultDto(false, "Valid Alert ID and Status (Open, Acknowledged, Resolved) are required.", alertId);

        var alert = await db.Alerts.FirstOrDefaultAsync(a => a.Id == alertId.Trim(), ct);
        if (alert is null)
            return new EntityCommandResultDto(false, "Alert not found.", alertId);

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            if (string.IsNullOrWhiteSpace(adminZoneId) ||
                !string.Equals(alert.ZoneId, adminZoneId, StringComparison.OrdinalIgnoreCase))
            {
                return new EntityCommandResultDto(false, "Access denied: alert belongs to another zone.", alertId);
            }
        }

        var normalized = AllowedAlertStatuses.First(s => s.Equals(trimmedStatus, StringComparison.OrdinalIgnoreCase));
        alert.Status = normalized;

        await db.SaveChangesAsync(ct);
        await auditLogger.LogAsync("UpdateAlertStatus", $"Alert:{alert.Id} -> {alert.Status}", "Success", ct);

        return new EntityCommandResultDto(true, null, alert.Id);
    }

    public async Task<EntityCommandResultDto> PayBillAsync(string billId, string? paymentReference, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(billId))
            return new EntityCommandResultDto(false, "Bill ID is required.", null);

        var bill = await db.Bills.FirstOrDefaultAsync(b => b.Id == billId.Trim(), ct);
        if (bill is null)
            return new EntityCommandResultDto(false, "Bill not found.", billId);

        if (currentUser.IsEndUser && !string.Equals(bill.UserId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return new EntityCommandResultDto(false, "Access denied: you can only pay your own bills.", billId);

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            var meterZone = await db.Meters
                .Where(m => m.Id == bill.MeterId)
                .Select(m => m.ZoneId)
                .FirstOrDefaultAsync(ct);

            if (string.IsNullOrWhiteSpace(adminZoneId) ||
                !string.Equals(meterZone, adminZoneId, StringComparison.OrdinalIgnoreCase))
            {
                return new EntityCommandResultDto(false, "Access denied: bill belongs to another zone.", billId);
            }
        }

        if (bill.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase))
            return new EntityCommandResultDto(false, "This bill is already marked as Paid.", bill.Id);

        bill.Status = "Paid";
        bill.PaidOn = DateOnly.FromDateTime(DateTime.UtcNow);

        db.Set<AppNotification>().Add(new AppNotification
        {
            Id = $"ntf-{Guid.NewGuid().ToString("N")[..6]}",
            UserId = bill.UserId,
            Title = $"Payment Received — {bill.Month}",
            Message = $"Bill {bill.Id} for ₹{bill.Amount:N2} (Meter {bill.MeterId}) was settled on {bill.PaidOn:yyyy-MM-dd}.",
            Type = "billing",
            Read = false,
            CreatedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
        var refNote = string.IsNullOrWhiteSpace(paymentReference) ? string.Empty : $" Ref:{paymentReference.Trim()}";
        await auditLogger.LogAsync("PayBill", $"Bill:{bill.Id} (₹{bill.Amount:N2}{refNote})", "Success", ct);

        return new EntityCommandResultDto(true, null, bill.Id);
    }

    public async Task<EntityCommandResultDto> UpdateZoneSettingsAsync(UpdateZoneSettingsRequestDto request, CancellationToken ct = default)
    {
        var adminZoneId = currentUser.IsZoneAdmin ? await zoneScope.ResolveZoneAdminZoneIdAsync(ct) : null;
        var effectiveZoneId = currentUser.IsZoneAdmin ? adminZoneId : request.ZoneId?.Trim();
        if (string.IsNullOrWhiteSpace(effectiveZoneId))
            return new EntityCommandResultDto(false, "Zone ID is required.", null);

        if (request.HighConsumption <= request.LowConsumption)
            return new EntityCommandResultDto(false, "High consumption threshold must be greater than low consumption threshold.", effectiveZoneId);

        var settings = await db.ZoneSettings.FirstOrDefaultAsync(s => s.ZoneId == effectiveZoneId, ct);
        if (settings is null)
        {
            settings = new ZoneSettings
            {
                Id = $"zset-{Guid.NewGuid().ToString("N")[..6]}",
                ZoneId = effectiveZoneId
            };
            db.ZoneSettings.Add(settings);
        }

        settings.HighConsumption = request.HighConsumption;
        settings.LowConsumption = request.LowConsumption;
        settings.AbnormalFrequencyHours = request.AbnormalFrequencyHours > 0 ? request.AbnormalFrequencyHours : 24;
        settings.InactiveMeterDays = request.InactiveMeterDays > 0 ? request.InactiveMeterDays : 7;
        settings.EmailEnabled = request.EmailEnabled;
        settings.SmsEnabled = request.SmsEnabled;
        settings.Version += 1;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new EntityCommandResultDto(false, "Zone settings were modified concurrently. Please refresh and retry.", effectiveZoneId);
        }
        await auditLogger.LogAsync("UpdateZoneSettings", $"ZoneSettings:{effectiveZoneId}", "Success", ct);

        return new EntityCommandResultDto(true, null, settings.Id);
    }

    public async Task<EntityCommandResultDto> UpdateEnterpriseSettingsAsync(UpdateEnterpriseSettingsRequestDto request, CancellationToken ct = default)
    {
        if (request.DataRetentionYears < 1 || request.AuditRetentionYears < 1 || request.AutoLogoutMinutes < 5)
            return new EntityCommandResultDto(false, "Retention years must be >= 1 and auto-logout must be >= 5 minutes.", null);

        var settings = await db.EnterpriseSettings.FirstOrDefaultAsync(ct);
        if (settings is null)
        {
            settings = new EnterpriseSettings { Id = "ent-settings-01" };
            db.EnterpriseSettings.Add(settings);
        }

        settings.DataRetentionYears = request.DataRetentionYears;
        settings.AutoLogoutMinutes = request.AutoLogoutMinutes;
        settings.AuditRetentionYears = request.AuditRetentionYears;
        settings.TimeZone = string.IsNullOrWhiteSpace(request.TimeZone) ? "Asia/Kolkata" : request.TimeZone.Trim();
        settings.Language = string.IsNullOrWhiteSpace(request.Language) ? "en-IN" : request.Language.Trim();
        settings.Currency = string.IsNullOrWhiteSpace(request.Currency) ? "INR" : request.Currency.Trim();
        settings.EmailEnabled = request.EmailEnabled;
        settings.SmsEnabled = request.SmsEnabled;
        settings.Version += 1;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new EntityCommandResultDto(false, "Enterprise settings were modified concurrently. Please refresh and retry.", settings.Id);
        }
        await auditLogger.LogAsync("UpdateEnterpriseSettings", $"EnterpriseSettings:{settings.Id}", "Success", ct);

        return new EntityCommandResultDto(true, null, settings.Id);
    }

    public async Task<EntityCommandResultDto> UpdateUserNotificationPreferenceAsync(UpdateUserNotificationPreferenceRequestDto request, CancellationToken ct = default)
    {
        var effectiveUserId = currentUser.IsEnterpriseAdmin && !string.IsNullOrWhiteSpace(request.UserId)
            ? request.UserId.Trim()
            : currentUser.DomainUserId;

        if (string.IsNullOrWhiteSpace(effectiveUserId))
            return new EntityCommandResultDto(false, "User ID could not be resolved.", null);

        var pref = await db.UserNotificationPreferences.FirstOrDefaultAsync(p => p.UserId == effectiveUserId, ct);
        if (pref is null)
        {
            pref = new UserNotificationPreference
            {
                Id = $"npref-{Guid.NewGuid().ToString("N")[..6]}",
                UserId = effectiveUserId
            };
            db.UserNotificationPreferences.Add(pref);
        }

        pref.EmailEnabled = request.EmailEnabled;
        pref.SmsEnabled = request.SmsEnabled;

        await db.SaveChangesAsync(ct);
        await auditLogger.LogAsync("UpdateNotificationPrefs", $"User:{effectiveUserId}", "Success", ct);

        return new EntityCommandResultDto(true, null, pref.Id);
    }

    public async Task<EntityCommandResultDto> MarkNotificationReadAsync(string notificationId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(notificationId))
            return new EntityCommandResultDto(false, "Notification ID is required.", null);

        var trimmedId = notificationId.Trim();
        var ntf = await db.Set<AppNotification>().FirstOrDefaultAsync(item => item.Id == trimmedId, ct);
        if (ntf is null)
            return new EntityCommandResultDto(false, "Notification not found.", notificationId);

        if ((currentUser.IsEndUser || currentUser.IsZoneAdmin) &&
            !string.Equals(ntf.UserId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return new EntityCommandResultDto(false, "Access denied.", notificationId);

        ntf.Read = true;
        await db.SaveChangesAsync(ct);
        return new EntityCommandResultDto(true, null, ntf.Id);
    }

    public async Task<EntityCommandResultDto> MarkAllNotificationsReadAsync(CancellationToken ct = default)
    {
        var user = await ResolveCurrentDomainUserAsync(ct);
        if (user is null)
            return new EntityCommandResultDto(false, "User context unavailable.", null);

        var unread = await db.Set<AppNotification>()
            .Where(n => n.UserId == user.Id && !n.Read)
            .ToListAsync(ct);

        foreach (var n in unread)
            n.Read = true;

        await db.SaveChangesAsync(ct);
        return new EntityCommandResultDto(true, null, unread.Count.ToString());
    }

    public async Task<UserProfileDto?> GetMyProfileAsync(CancellationToken ct = default)
    {
        var user = await ResolveCurrentDomainUserAsync(ct);
        if (user is null) return null;

        var zoneName = !string.IsNullOrWhiteSpace(user.ZoneId)
            ? await db.Zones.Where(z => z.Id == user.ZoneId).Select(z => z.Name).FirstOrDefaultAsync(ct)
            : null;

        return new UserProfileDto(
            user.Id, user.Name, user.Email, user.Phone, user.Role, user.ZoneId, zoneName, user.Status, user.JoinedAt);
    }

    public async Task<EntityCommandResultDto> UpdateMyProfileAsync(string name, string phone, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            return new EntityCommandResultDto(false, "Display name is required.", null);

        var user = await ResolveCurrentDomainUserAsync(ct);
        if (user is null)
            return new EntityCommandResultDto(false, "Profile record not found.", null);

        user.Name = name.Trim();
        user.Phone = phone?.Trim() ?? string.Empty;
        user.Version += 1;

        var meters = await db.Meters.Where(m => m.OwnerId == user.Id).ToListAsync(ct);
        foreach (var m in meters)
            m.OwnerName = user.Name;

        var identityUser = await userManager.Users.FirstOrDefaultAsync(
            u => u.DomainUserId == user.Id || u.Email == user.Email, ct);
        if (identityUser is not null)
        {
            identityUser.FullName = user.Name;
            identityUser.PhoneNumber = user.Phone;
            await userManager.UpdateAsync(identityUser);
        }

        await db.SaveChangesAsync(ct);
        await auditLogger.LogAsync("UpdateProfile", $"User:{user.Id}", "Success", ct);
        return new EntityCommandResultDto(true, null, user.Id);
    }

    public async Task<EntityCommandResultDto> ChangeMyPasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
            return new EntityCommandResultDto(false, "Current and new password are required.", null);

        var identityUser = !string.IsNullOrWhiteSpace(currentUser.IdentityUserId)
            ? await userManager.FindByIdAsync(currentUser.IdentityUserId)
            : (!string.IsNullOrWhiteSpace(currentUser.Email) ? await userManager.FindByEmailAsync(currentUser.Email) : null);

        if (identityUser is null)
            return new EntityCommandResultDto(false, "Authenticated account not found.", null);

        var result = await userManager.ChangePasswordAsync(identityUser, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            var err = string.Join(" ", result.Errors.Select(e => e.Description));
            return new EntityCommandResultDto(false, err, identityUser.Id);
        }

        if (!string.IsNullOrWhiteSpace(identityUser.Email))
        {
            try
            {
                await emailSender.SendPasswordChangedEmailAsync(identityUser.Email, identityUser.FullName, DateTime.UtcNow, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Password-change confirmation email could not be sent to {Email}.", identityUser.Email);
            }
        }

        await auditLogger.LogAsync("ChangePassword", $"User:{identityUser.Email}", "Success", ct);
        return new EntityCommandResultDto(true, null, identityUser.Id);
    }

    private async Task<AppUser?> ResolveCurrentDomainUserAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(currentUser.DomainUserId))
        {
            var byDomain = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == currentUser.DomainUserId, ct);
            if (byDomain is not null) return byDomain;
        }
        if (!string.IsNullOrWhiteSpace(currentUser.IdentityUserId))
        {
            var identityUser = await userManager.FindByIdAsync(currentUser.IdentityUserId);
            if (identityUser is not null)
            {
                if (!string.IsNullOrWhiteSpace(identityUser.DomainUserId))
                {
                    var byId = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == identityUser.DomainUserId, ct);
                    if (byId is not null) return byId;
                }
                if (!string.IsNullOrWhiteSpace(identityUser.Email))
                {
                    var byEmail = await db.AppUsers.FirstOrDefaultAsync(
                        u => u.Email.ToLower() == identityUser.Email.Trim().ToLower(), ct);
                    if (byEmail is not null) return byEmail;
                }
            }
        }
        if (!string.IsNullOrWhiteSpace(currentUser.Email))
            return await db.AppUsers.FirstOrDefaultAsync(u => u.Email.ToLower() == currentUser.Email.Trim().ToLower(), ct);
        return null;
    }
}
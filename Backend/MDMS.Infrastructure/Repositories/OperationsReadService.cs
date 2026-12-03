using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class OperationsReadService(ApplicationDbContext db) : IOperationsReadService
{
    public async Task<IReadOnlyList<AlertDto>> GetAlertsAsync(
        string? zoneId = null,
        string? severity = null,
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.Alerts.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(zoneId))
            query = query.Where(a => a.ZoneId == zoneId.Trim());

        if (!string.IsNullOrWhiteSpace(severity))
            query = query.Where(a => a.Severity == severity.Trim());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(a => a.Status == status.Trim());

        return await query
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new AlertDto(
                a.Id,
                a.ZoneId,
                a.ZoneName,
                a.MeterId,
                a.Title,
                a.Severity,
                a.Status,
                a.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(
        string? userId = null,
        bool unreadOnly = false,
        CancellationToken cancellationToken = default)
    {
        var query = db.Notifications.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(userId))
            query = query.Where(n => n.UserId == userId.Trim());

        if (unreadOnly)
            query = query.Where(n => !n.Read);

        return await query
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => new NotificationDto(
                n.Id,
                n.UserId,
                n.Title,
                n.Message,
                n.Type,
                n.Read,
                n.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditLogDto>> GetAuditLogsAsync(
        string? user = null,
        string? status = null,
        DateOnly? date = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(user))
        {
            var term = user.Trim().ToLower();
            query = query.Where(l =>
                l.UserName.ToLower().Contains(term) ||
                l.UserId.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(l => l.Status == status.Trim());

        if (date.HasValue)
        {
            var start = DateTime.SpecifyKind(date.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            var end = start.AddDays(1);
            query = query.Where(l => l.Timestamp >= start && l.Timestamp < end);
        }

        return await query
            .OrderByDescending(l => l.Timestamp)
            .Select(l => new AuditLogDto(
                l.Id,
                l.Timestamp,
                l.UserId,
                l.UserName,
                l.Action,
                l.Resource,
                l.Status))
            .ToListAsync(cancellationToken);
    }

    public async Task<ZoneSettingsDto?> GetZoneSettingsAsync(
        string? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.ZoneSettings.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(zoneId))
            query = query.Where(s => s.ZoneId == zoneId.Trim());

        return await query
            .Select(s => new ZoneSettingsDto(
                s.Id,
                s.ZoneId,
                s.HighConsumption,
                s.LowConsumption,
                s.AbnormalFrequencyHours,
                s.InactiveMeterDays,
                s.EmailEnabled,
                s.SmsEnabled))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(
        CancellationToken cancellationToken = default)
    {
        return await db.EnterpriseSettings
            .AsNoTracking()
            .Select(s => new EnterpriseSettingsDto(
                s.Id,
                s.DataRetentionYears,
                s.AutoLogoutMinutes,
                s.AuditRetentionYears,
                s.TimeZone,
                s.Language,
                s.Currency,
                s.EmailEnabled,
                s.SmsEnabled))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<UserNotificationPreferenceDto?> GetUserNotificationPreferencesAsync(
        string? userId = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.UserNotificationPreferences.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(userId))
            query = query.Where(p => p.UserId == userId.Trim());

        return await query
            .Select(p => new UserNotificationPreferenceDto(
                p.Id,
                p.UserId,
                p.EmailEnabled,
                p.SmsEnabled))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
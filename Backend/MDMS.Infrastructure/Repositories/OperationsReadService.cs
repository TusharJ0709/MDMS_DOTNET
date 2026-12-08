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
        CancellationToken cancellationToken = default,
        string? ownerId = null)
    {
        var query = BuildAlertFilterQuery(zoneId, severity, status, null, null, ownerId);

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
                a.CreatedAt,
                a.Consumption,
                a.Threshold))
            .ToListAsync(cancellationToken);
    }

    public async Task<PagedResultDto<AlertDto>> GetAlertsPagedAsync(
        string? zoneId = null,
        string? severity = null,
        string? status = null,
        string? meterId = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default,
        string? ownerId = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = BuildAlertFilterQuery(zoneId, severity, status, meterId, search, ownerId);
        var totalCount = await query.CountAsync(cancellationToken);
        var asc = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);

        query = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "severity" => asc ? query.OrderBy(a => a.Severity) : query.OrderByDescending(a => a.Severity),
            "status" => asc ? query.OrderBy(a => a.Status) : query.OrderByDescending(a => a.Status),
            "meterid" => asc ? query.OrderBy(a => a.MeterId) : query.OrderByDescending(a => a.MeterId),
            "zonename" => asc ? query.OrderBy(a => a.ZoneName) : query.OrderByDescending(a => a.ZoneName),
            _ => asc ? query.OrderBy(a => a.CreatedAt) : query.OrderByDescending(a => a.CreatedAt)
        };

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AlertDto(
                a.Id,
                a.ZoneId,
                a.ZoneName,
                a.MeterId,
                a.Title,
                a.Severity,
                a.Status,
                a.CreatedAt,
                a.Consumption,
                a.Threshold))
            .ToListAsync(cancellationToken);

        return new PagedResultDto<AlertDto>(items, page, pageSize, totalCount);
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

    public async Task<PagedResultDto<NotificationDto>> GetNotificationsPagedAsync(
        string? userId = null,
        bool unreadOnly = false,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Notifications.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(userId))
            query = query.Where(n => n.UserId == userId.Trim());

        if (unreadOnly)
            query = query.Where(n => !n.Read);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(n =>
                n.Title.ToLower().Contains(term) ||
                n.Message.ToLower().Contains(term) ||
                n.Type.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var asc = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);

        query = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "title" => asc ? query.OrderBy(n => n.Title) : query.OrderByDescending(n => n.Title),
            "type" => asc ? query.OrderBy(n => n.Type) : query.OrderByDescending(n => n.Type),
            "read" => asc ? query.OrderBy(n => n.Read).ThenByDescending(n => n.CreatedAt) : query.OrderByDescending(n => n.Read).ThenByDescending(n => n.CreatedAt),
            _ => asc ? query.OrderBy(n => n.CreatedAt) : query.OrderByDescending(n => n.CreatedAt)
        };

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NotificationDto(
                n.Id,
                n.UserId,
                n.Title,
                n.Message,
                n.Type,
                n.Read,
                n.CreatedAt))
            .ToListAsync(cancellationToken);

        return new PagedResultDto<NotificationDto>(items, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyList<AuditLogDto>> GetAuditLogsAsync(
        string? user = null,
        string? status = null,
        DateOnly? date = null,
        CancellationToken cancellationToken = default)
    {
        var query = BuildAuditFilterQuery(user, null, null, status, date, date);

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

    public async Task<PagedResultDto<AuditLogDto>> GetAuditLogsPagedAsync(
        string? user = null,
        string? action = null,
        string? resource = null,
        string? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 15,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = BuildAuditFilterQuery(user, action, resource, status, from, to);
        var totalCount = await query.CountAsync(cancellationToken);
        var asc = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);

        query = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "username" => asc ? query.OrderBy(l => l.UserName) : query.OrderByDescending(l => l.UserName),
            "action" => asc ? query.OrderBy(l => l.Action) : query.OrderByDescending(l => l.Action),
            "resource" => asc ? query.OrderBy(l => l.Resource) : query.OrderByDescending(l => l.Resource),
            "status" => asc ? query.OrderBy(l => l.Status) : query.OrderByDescending(l => l.Status),
            _ => asc ? query.OrderBy(l => l.Timestamp) : query.OrderByDescending(l => l.Timestamp)
        };

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new AuditLogDto(
                l.Id,
                l.Timestamp,
                l.UserId,
                l.UserName,
                l.Action,
                l.Resource,
                l.Status))
            .ToListAsync(cancellationToken);

        return new PagedResultDto<AuditLogDto>(items, page, pageSize, totalCount);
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

    private IQueryable<MDMS.Domain.Entities.Alert> BuildAlertFilterQuery(
        string? zoneId,
        string? severity,
        string? status,
        string? meterId,
        string? search,
        string? ownerId = null)
    {
        var query = db.Alerts.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(ownerId))
        {
            var trimmedOwner = ownerId.Trim();
            query = query.Where(a => db.Meters.Any(m => m.Id == a.MeterId && m.OwnerId == trimmedOwner));
        }

        if (!string.IsNullOrWhiteSpace(zoneId))
            query = query.Where(a => a.ZoneId == zoneId.Trim());

        if (!string.IsNullOrWhiteSpace(severity))
            query = query.Where(a => a.Severity.ToLower() == severity.Trim().ToLower());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(a => a.Status.ToLower() == status.Trim().ToLower());

        if (!string.IsNullOrWhiteSpace(meterId))
            query = query.Where(a => a.MeterId.ToLower().Contains(meterId.Trim().ToLower()));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(a =>
                a.Title.ToLower().Contains(term) ||
                a.MeterId.ToLower().Contains(term) ||
                a.Id.ToLower().Contains(term));
        }

        return query;
    }

    private IQueryable<MDMS.Domain.Entities.AuditLog> BuildAuditFilterQuery(
        string? user,
        string? action,
        string? resource,
        string? status,
        DateOnly? from,
        DateOnly? to)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(user))
        {
            var term = user.Trim().ToLower();
            query = query.Where(l =>
                l.UserName.ToLower().Contains(term) ||
                l.UserId.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(action))
        {
            var act = action.Trim().ToLower();
            query = query.Where(l => l.Action.ToLower().Contains(act));
        }

        if (!string.IsNullOrWhiteSpace(resource))
        {
            var res = resource.Trim().ToLower();
            query = query.Where(l => l.Resource.ToLower().Contains(res));
        }

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(l => l.Status.ToLower() == status.Trim().ToLower());

        if (from.HasValue)
        {
            var start = DateTime.SpecifyKind(from.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            query = query.Where(l => l.Timestamp >= start);
        }

        if (to.HasValue)
        {
            var end = DateTime.SpecifyKind(to.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc).AddDays(1);
            query = query.Where(l => l.Timestamp < end);
        }

        return query;
    }
}

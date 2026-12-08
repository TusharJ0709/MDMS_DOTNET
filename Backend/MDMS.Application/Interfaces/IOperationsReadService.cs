using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IOperationsReadService
{
    Task<IReadOnlyList<AlertDto>> GetAlertsAsync(
        string? zoneId = null,
        string? severity = null,
        string? status = null,
        CancellationToken cancellationToken = default,
        string? ownerId = null);

    Task<PagedResultDto<AlertDto>> GetAlertsPagedAsync(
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
        string? ownerId = null);

    Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(
        string? userId = null,
        bool unreadOnly = false,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<NotificationDto>> GetNotificationsPagedAsync(
        string? userId = null,
        bool unreadOnly = false,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AuditLogDto>> GetAuditLogsAsync(
        string? user = null,
        string? status = null,
        DateOnly? date = null,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<AuditLogDto>> GetAuditLogsPagedAsync(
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
        CancellationToken cancellationToken = default);

    Task<ZoneSettingsDto?> GetZoneSettingsAsync(
        string? zoneId = null,
        CancellationToken cancellationToken = default);

    Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(
        CancellationToken cancellationToken = default);

    Task<UserNotificationPreferenceDto?> GetUserNotificationPreferencesAsync(
        string? userId = null,
        CancellationToken cancellationToken = default);
}

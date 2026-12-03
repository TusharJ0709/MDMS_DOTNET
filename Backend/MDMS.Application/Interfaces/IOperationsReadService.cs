using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IOperationsReadService
{
    Task<IReadOnlyList<AlertDto>> GetAlertsAsync(
        string? zoneId = null,
        string? severity = null,
        string? status = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(
        string? userId = null,
        bool unreadOnly = false,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AuditLogDto>> GetAuditLogsAsync(
        string? user = null,
        string? status = null,
        DateOnly? date = null,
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
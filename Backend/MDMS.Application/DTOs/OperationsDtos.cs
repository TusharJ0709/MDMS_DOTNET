namespace MDMS.Application.DTOs;

public sealed record AlertDto(
    string Id,
    string ZoneId,
    string ZoneName,
    string MeterId,
    string Title,
    string Severity,
    string Status,
    DateTime CreatedAt,
    decimal? ConsumptionKwh = null,
    decimal? ThresholdKwh = null,
    string? BillingMonth = null);

public sealed record NotificationDto(
    string Id,
    string UserId,
    string Title,
    string Message,
    string Type,
    bool Read,
    DateTime CreatedAt);

public sealed record AuditLogDto(
    string Id,
    DateTime Timestamp,
    string UserId,
    string UserName,
    string Action,
    string Resource,
    string Status);

public sealed record ZoneSettingsDto(
    string Id,
    string ZoneId,
    double HighConsumption,
    double LowConsumption,
    int AbnormalFrequencyHours,
    int InactiveMeterDays,
    bool EmailEnabled,
    bool SmsEnabled);

public sealed record EnterpriseSettingsDto(
    string Id,
    int DataRetentionYears,
    int AutoLogoutMinutes,
    int AuditRetentionYears,
    string TimeZone,
    string Language,
    string Currency,
    bool EmailEnabled,
    bool SmsEnabled);

public sealed record UserNotificationPreferenceDto(
    string Id,
    string UserId,
    bool EmailEnabled,
    bool SmsEnabled);

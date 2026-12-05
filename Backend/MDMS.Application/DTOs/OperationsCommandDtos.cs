namespace MDMS.Application.DTOs;

public sealed record UpdateAlertStatusRequestDto(string Status);

public sealed record PayBillRequestDto(string? PaymentReference = null);

public sealed record UpdateZoneSettingsRequestDto(
    string? ZoneId,
    double HighConsumption,
    double LowConsumption,
    int AbnormalFrequencyHours,
    int InactiveMeterDays,
    bool EmailEnabled,
    bool SmsEnabled);

public sealed record UpdateEnterpriseSettingsRequestDto(
    int DataRetentionYears,
    int AutoLogoutMinutes,
    int AuditRetentionYears,
    string TimeZone,
    string Language,
    string Currency,
    bool EmailEnabled,
    bool SmsEnabled);

public sealed record UpdateUserNotificationPreferenceRequestDto(
    string? UserId,
    bool EmailEnabled,
    bool SmsEnabled);

public sealed record UserProfileDto(
    string Id,
    string Name,
    string Email,
    string Phone,
    string Role,
    string? ZoneId,
    string? ZoneName,
    string Status,
    DateOnly JoinedAt);

public sealed record UpdateProfileRequestDto(string Name, string Phone);
using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IOperationsCommandService
{
    Task<EntityCommandResultDto> UpdateAlertStatusAsync(string alertId, string status, CancellationToken ct = default);
    Task<EntityCommandResultDto> PayBillAsync(string billId, string? paymentReference, CancellationToken ct = default);
    Task<EntityCommandResultDto> UpdateZoneSettingsAsync(UpdateZoneSettingsRequestDto request, CancellationToken ct = default);
    Task<EntityCommandResultDto> UpdateEnterpriseSettingsAsync(UpdateEnterpriseSettingsRequestDto request, CancellationToken ct = default);
    Task<EntityCommandResultDto> UpdateUserNotificationPreferenceAsync(UpdateUserNotificationPreferenceRequestDto request, CancellationToken ct = default);
    Task<EntityCommandResultDto> MarkNotificationReadAsync(string notificationId, CancellationToken ct = default);
    Task<EntityCommandResultDto> MarkAllNotificationsReadAsync(CancellationToken ct = default);
Task<UserProfileDto?> GetMyProfileAsync(CancellationToken ct = default);
Task<EntityCommandResultDto> UpdateMyProfileAsync(string name, string phone, CancellationToken ct = default);
Task<EntityCommandResultDto> ChangeMyPasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default);
}
using System.Net;
using System.Net.Http.Json;
using MDMS.Web.DTOs;

namespace MDMS.Web.Services.ApiClient;

public sealed class MdmsApiClient(IHttpClientFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient("MDMS.API");

    private static string BuildQuery(params (string Key, string? Value)[] parameters)
    {
        var valid = parameters
            .Where(p => !string.IsNullOrWhiteSpace(p.Value))
            .Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value!.Trim())}")
            .ToArray();
        return valid.Length > 0 ? "?" + string.Join("&", valid) : string.Empty;
    }

    private async Task<T?> GetOrNullAsync<T>(string uri, CancellationToken ct)
    {
        using var response = await _http.GetAsync(uri, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return default;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
    }

    // Dashboards
    public Task<EndUserDashboardDto?> GetEndUserDashboardAsync(string? userId = null, CancellationToken ct = default) =>
        GetOrNullAsync<EndUserDashboardDto>($"api/dashboard/end-user{BuildQuery(("userId", userId))}", ct);

    public Task<ZoneDashboardDto?> GetZoneDashboardAsync(string? zoneId = null, CancellationToken ct = default) =>
        GetOrNullAsync<ZoneDashboardDto>($"api/dashboard/zone{BuildQuery(("zoneId", zoneId))}", ct);

    public Task<EnterpriseDashboardDto?> GetEnterpriseDashboardAsync(CancellationToken ct = default) =>
        GetOrNullAsync<EnterpriseDashboardDto>("api/dashboard/enterprise", ct);

    // Customers & Meters
    public async Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(string? zoneId = null, string? role = null, string? status = null, string? q = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<CustomerDto>>($"api/customers{BuildQuery(("zoneId", zoneId), ("role", role), ("status", status), ("q", q))}", ct) ?? [];

    public Task<CustomerDetailsDto?> GetCustomerByIdAsync(string id, CancellationToken ct = default) =>
        GetOrNullAsync<CustomerDetailsDto>($"api/customers/{Uri.EscapeDataString(id)}", ct);

    public async Task<IReadOnlyList<MeterDto>> GetMetersAsync(string? zoneId = null, string? ownerId = null, string? status = null, string? q = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<MeterDto>>($"api/meters{BuildQuery(("zoneId", zoneId), ("ownerId", ownerId), ("status", status), ("q", q))}", ct) ?? [];

    public Task<MeterDto?> GetMeterByIdAsync(string id, CancellationToken ct = default) =>
        GetOrNullAsync<MeterDto>($"api/meters/{Uri.EscapeDataString(id)}", ct);

    public Task<MeterReadingsResponseDto?> GetMeterReadingsAsync(string meterId, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default) =>
        GetOrNullAsync<MeterReadingsResponseDto>($"api/meters/{Uri.EscapeDataString(meterId)}/readings{BuildQuery(("from", from?.ToString("yyyy-MM-dd")), ("to", to?.ToString("yyyy-MM-dd")))}", ct);

    // Bills
    public async Task<IReadOnlyList<BillDto>> GetBillsAsync(string? userId = null, string? meterId = null, string? status = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<BillDto>>($"api/bills{BuildQuery(("userId", userId), ("meterId", meterId), ("status", status))}", ct) ?? [];

    public Task<BillDetailsDto?> GetBillByIdAsync(string id, CancellationToken ct = default) =>
        GetOrNullAsync<BillDetailsDto>($"api/bills/{Uri.EscapeDataString(id)}", ct);

    // Alerts, Notifications, Audit Logs & Settings
    public async Task<IReadOnlyList<AlertDto>> GetAlertsAsync(string? zoneId = null, string? severity = null, string? status = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<AlertDto>>($"api/alerts{BuildQuery(("zoneId", zoneId), ("severity", severity), ("status", status))}", ct) ?? [];

    public async Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(string? userId = null, bool unreadOnly = false, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<NotificationDto>>($"api/notifications{BuildQuery(("userId", userId), ("unreadOnly", unreadOnly ? "true" : null))}", ct) ?? [];

    public async Task<IReadOnlyList<AuditLogDto>> GetAuditLogsAsync(string? user = null, string? status = null, DateOnly? date = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<AuditLogDto>>($"api/audit-logs{BuildQuery(("user", user), ("status", status), ("date", date?.ToString("yyyy-MM-dd")))}", ct) ?? [];

    public Task<ZoneSettingsDto?> GetZoneSettingsAsync(string? zoneId = null, CancellationToken ct = default) =>
        GetOrNullAsync<ZoneSettingsDto>($"api/settings/zone{BuildQuery(("zoneId", zoneId))}", ct);

    public Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(CancellationToken ct = default) =>
        GetOrNullAsync<EnterpriseSettingsDto>("api/settings/enterprise", ct);

    public Task<UserNotificationPreferenceDto?> GetUserNotificationPreferencesAsync(string? userId = null, CancellationToken ct = default) =>
        GetOrNullAsync<UserNotificationPreferenceDto>($"api/settings/notifications{BuildQuery(("userId", userId))}", ct);
}
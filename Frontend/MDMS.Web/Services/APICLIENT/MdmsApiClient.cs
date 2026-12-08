using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MDMS.Web.DTOs;

namespace MDMS.Web.Services.ApiClient;

public sealed class MdmsApiClient(HttpClient http)
{
    private readonly HttpClient _http = http;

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

    private static async Task<string> ExtractErrorAsync(HttpResponseMessage response, string fallback, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrWhiteSpace(body)) return fallback;

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String)
                return err.GetString() ?? fallback;
            if (doc.RootElement.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                return detail.GetString() ?? fallback;
            if (doc.RootElement.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                return title.GetString() ?? fallback;
        }
        catch
        {
            // Fall through to raw trimmed text
        }

        return body.Length > 220 ? body[..220] + "..." : body;
    }

    // Dashboards
    public Task<EndUserDashboardDto?> GetEndUserDashboardAsync(string? userId = null, CancellationToken ct = default) =>
        GetOrNullAsync<EndUserDashboardDto>($"api/dashboard/end-user{BuildQuery(("userId", userId))}", ct);

    public Task<ZoneDashboardDto?> GetZoneDashboardAsync(string? zoneId = null, CancellationToken ct = default) =>
        GetOrNullAsync<ZoneDashboardDto>($"api/dashboard/zone{BuildQuery(("zoneId", zoneId))}", ct);

    public Task<EnterpriseDashboardDto?> GetEnterpriseDashboardAsync(CancellationToken ct = default) =>
        GetOrNullAsync<EnterpriseDashboardDto>("api/dashboard/enterprise", ct);

    // Zones & Map
    public async Task<IReadOnlyList<ZoneDto>> GetZonesAsync(CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<ZoneDto>>("api/zones", ct) ?? [];

    public Task<PagedResultDto<ZoneDto>?> GetZonesPagedAsync(
        string? q = null, string? status = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken ct = default) =>
        GetOrNullAsync<PagedResultDto<ZoneDto>>(
            $"api/zones/paged{BuildQuery(("q", q), ("status", status), ("sortBy", sortBy), ("sortDir", sortDir), ("page", page.ToString()), ("pageSize", pageSize.ToString()))}", ct);

    public async Task<IReadOnlyList<ZoneMapMarkerDto>> GetZoneMapSummaryAsync(CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<ZoneMapMarkerDto>>("api/zones/map-summary", ct) ?? [];

    // Customers & Meters
    public async Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(string? zoneId = null, string? role = null, string? status = null, string? q = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<CustomerDto>>($"api/customers{BuildQuery(("zoneId", zoneId), ("role", role), ("status", status), ("q", q))}", ct) ?? [];

    public Task<PagedResultDto<CustomerDto>?> GetCustomersPagedAsync(
        string? zoneId = null, string? role = null, string? status = null, string? q = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken ct = default) =>
        GetOrNullAsync<PagedResultDto<CustomerDto>>(
            $"api/customers/paged{BuildQuery(("zoneId", zoneId), ("role", role), ("status", status), ("q", q), ("sortBy", sortBy), ("sortDir", sortDir), ("page", page.ToString()), ("pageSize", pageSize.ToString()))}", ct);

    public Task<CustomerDetailsDto?> GetCustomerByIdAsync(string id, CancellationToken ct = default) =>
        GetOrNullAsync<CustomerDetailsDto>($"api/customers/{Uri.EscapeDataString(id)}", ct);

    public async Task<IReadOnlyList<MeterDto>> GetMetersAsync(string? zoneId = null, string? ownerId = null, string? status = null, string? q = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<MeterDto>>($"api/meters{BuildQuery(("zoneId", zoneId), ("ownerId", ownerId), ("status", status), ("q", q))}", ct) ?? [];

    public Task<PagedResultDto<MeterDto>?> GetMetersPagedAsync(
        string? zoneId = null, string? ownerId = null, string? status = null, string? q = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken ct = default) =>
        GetOrNullAsync<PagedResultDto<MeterDto>>(
            $"api/meters/paged{BuildQuery(("zoneId", zoneId), ("ownerId", ownerId), ("status", status), ("q", q), ("sortBy", sortBy), ("sortDir", sortDir), ("page", page.ToString()), ("pageSize", pageSize.ToString()))}", ct);

    public Task<MeterDto?> GetMeterByIdAsync(string id, CancellationToken ct = default) =>
        GetOrNullAsync<MeterDto>($"api/meters/{Uri.EscapeDataString(id)}", ct);

    public Task<MeterReadingsResponseDto?> GetMeterReadingsAsync(string meterId, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default) =>
        GetOrNullAsync<MeterReadingsResponseDto>($"api/meters/{Uri.EscapeDataString(meterId)}/readings{BuildQuery(("from", from?.ToString("yyyy-MM-dd")), ("to", to?.ToString("yyyy-MM-dd")))}", ct);

    public Task<PagedResultDto<DailyReadingDto>?> GetMeterDailyReadingsPagedAsync(
        string meterId, DateOnly? from = null, DateOnly? to = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken ct = default) =>
        GetOrNullAsync<PagedResultDto<DailyReadingDto>>(
            $"api/meters/{Uri.EscapeDataString(meterId)}/readings/paged{BuildQuery(("from", from?.ToString("yyyy-MM-dd")), ("to", to?.ToString("yyyy-MM-dd")), ("sortBy", sortBy), ("sortDir", sortDir), ("page", page.ToString()), ("pageSize", pageSize.ToString()))}", ct);

    // Bills
    public async Task<IReadOnlyList<BillDto>> GetBillsAsync(string? userId = null, string? meterId = null, string? status = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<BillDto>>($"api/bills{BuildQuery(("userId", userId), ("meterId", meterId), ("status", status))}", ct) ?? [];

    public Task<PagedResultDto<BillDto>?> GetBillsPagedAsync(
        string? userId = null, string? meterId = null, string? status = null, string? month = null, string? q = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken ct = default) =>
        GetOrNullAsync<PagedResultDto<BillDto>>(
            $"api/bills/paged{BuildQuery(("userId", userId), ("meterId", meterId), ("status", status), ("month", month), ("q", q), ("sortBy", sortBy), ("sortDir", sortDir), ("page", page.ToString()), ("pageSize", pageSize.ToString()))}", ct);

    public Task<BillDetailsDto?> GetBillByIdAsync(string id, CancellationToken ct = default) =>
        GetOrNullAsync<BillDetailsDto>($"api/bills/{Uri.EscapeDataString(id)}", ct);

    public async Task<(byte[]? Bytes, string FileName)> DownloadBillPdfAsync(string id, CancellationToken ct = default)
    {
        using var response = await _http.GetAsync($"api/bills/{Uri.EscapeDataString(id)}/pdf", ct);
        if (!response.IsSuccessStatusCode) return (null, string.Empty);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? $"MDMS-Bill-{id}.pdf";
        return (bytes, fileName);
    }

    // Alerts, Notifications, Audit Logs & Settings
    public async Task<IReadOnlyList<AlertDto>> GetAlertsAsync(string? zoneId = null, string? severity = null, string? status = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<AlertDto>>($"api/alerts{BuildQuery(("zoneId", zoneId), ("severity", severity), ("status", status))}", ct) ?? [];

    public Task<PagedResultDto<AlertDto>?> GetAlertsPagedAsync(
        string? zoneId = null, string? severity = null, string? status = null, string? meterId = null, string? q = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken ct = default) =>
        GetOrNullAsync<PagedResultDto<AlertDto>>(
            $"api/alerts/paged{BuildQuery(("zoneId", zoneId), ("severity", severity), ("status", status), ("meterId", meterId), ("q", q), ("sortBy", sortBy), ("sortDir", sortDir), ("page", page.ToString()), ("pageSize", pageSize.ToString()))}", ct);

    public async Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(string? userId = null, bool unreadOnly = false, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<NotificationDto>>($"api/notifications{BuildQuery(("userId", userId), ("unreadOnly", unreadOnly ? "true" : null))}", ct) ?? [];

    public Task<PagedResultDto<NotificationDto>?> GetNotificationsPagedAsync(
        string? userId = null, bool unreadOnly = false, string? q = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken ct = default) =>
        GetOrNullAsync<PagedResultDto<NotificationDto>>(
            $"api/notifications/paged{BuildQuery(("userId", userId), ("unreadOnly", unreadOnly ? "true" : null), ("q", q), ("sortBy", sortBy), ("sortDir", sortDir), ("page", page.ToString()), ("pageSize", pageSize.ToString()))}", ct);

    public async Task<bool> MarkNotificationReadAsync(string id, CancellationToken ct = default)
    {
        using var response = await _http.PatchAsync($"api/notifications/{Uri.EscapeDataString(id)}/read", null, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> MarkAllNotificationsReadAsync(CancellationToken ct = default)
    {
        using var response = await _http.PostAsync("api/notifications/read-all", null, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<IReadOnlyList<AuditLogDto>> GetAuditLogsAsync(string? user = null, string? status = null, DateOnly? date = null, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<AuditLogDto>>($"api/audit-logs{BuildQuery(("user", user), ("status", status), ("date", date?.ToString("yyyy-MM-dd")))}", ct) ?? [];

    public Task<PagedResultDto<AuditLogDto>?> GetAuditLogsPagedAsync(
        string? user = null, string? action = null, string? resource = null, string? status = null, DateOnly? from = null, DateOnly? to = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 15, CancellationToken ct = default) =>
        GetOrNullAsync<PagedResultDto<AuditLogDto>>(
            $"api/audit-logs/paged{BuildQuery(("user", user), ("action", action), ("resource", resource), ("status", status), ("from", from?.ToString("yyyy-MM-dd")), ("to", to?.ToString("yyyy-MM-dd")), ("sortBy", sortBy), ("sortDir", sortDir), ("page", page.ToString()), ("pageSize", pageSize.ToString()))}", ct);

    public Task<ZoneSettingsDto?> GetZoneSettingsAsync(string? zoneId = null, CancellationToken ct = default) =>
        GetOrNullAsync<ZoneSettingsDto>($"api/settings/zone{BuildQuery(("zoneId", zoneId))}", ct);

    public Task<EnterpriseSettingsDto?> GetEnterpriseSettingsAsync(CancellationToken ct = default) =>
        GetOrNullAsync<EnterpriseSettingsDto>("api/settings/enterprise", ct);

    public Task<UserNotificationPreferenceDto?> GetUserNotificationPreferencesAsync(string? userId = null, CancellationToken ct = default) =>
        GetOrNullAsync<UserNotificationPreferenceDto>($"api/settings/notifications{BuildQuery(("userId", userId))}", ct);

    public Task<UserProfileDto?> GetProfileAsync(CancellationToken ct = default) =>
        GetOrNullAsync<UserProfileDto>("api/settings/profile", ct);

    public async Task<(bool Ok, string? Error)> UpdateProfileAsync(string name, string phone, CancellationToken ct = default)
    {
        using var response = await _http.PutAsJsonAsync("api/settings/profile", new { Name = name, Phone = phone }, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to update profile.", ct));
    }

    // Auth
    public async Task<LoginResponseDto?> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        var (auth, _) = await LoginWithCookiesAsync(email, password, ct);
        return auth;
    }

    public async Task<(LoginResponseDto? Auth, IReadOnlyList<string> SetCookies)> LoginWithCookiesAsync(string email, string password, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/login", new { Email = email, Password = password }, ct);
        if (!response.IsSuccessStatusCode) return (null, []);
        var cookies = response.Headers.TryGetValues("Set-Cookie", out var vals) ? vals.ToList() : [];
        var auth = await response.Content.ReadFromJsonAsync<LoginResponseDto>(cancellationToken: ct);
        return (auth, cookies);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "api/auth/logout")
        {
            Content = JsonContent.Create(new { RefreshToken = refreshToken })
        };
        if (!string.IsNullOrWhiteSpace(refreshToken))
            req.Headers.Add("Cookie", $"mdms_refresh_token={Uri.EscapeDataString(refreshToken)}");

        using var _ = await _http.SendAsync(req, ct);
    }

    public async Task<(bool Ok, string? Error)> ForgotPasswordAsync(string email, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/forgot-password", new { Email = email }, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Unable to process password reset request.", ct));
    }

    public async Task<(bool Succeeded, string? Error)> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/reset-password", new { Email = email, Token = token, NewPassword = newPassword }, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Reset link is invalid or expired.", ct));
    }

    public async Task<(bool Succeeded, string? Error)> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/change-password", new { CurrentPassword = currentPassword, NewPassword = newPassword }, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to change password.", ct));
    }

    public sealed record AuthUserProfileDto(
        string Id,
        string FullName,
        string Email,
        string Role,
        string? ZoneId,
        string Status);

    public sealed record LoginResponseDto(
        string AccessToken,
        DateTime ExpiresAtUtc,
        AuthUserProfileDto User,
        string? RefreshToken = null,
        DateTime? RefreshTokenExpiresAtUtc = null);

    // Zone Commands
    public async Task<(bool Ok, string? Error)> CreateZoneAsync(
        string name, string location, string pincode, string? description, string? adminId, double? latitude = null, double? longitude = null, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/zones",
            new { Name = name, Location = location, Pincode = pincode, Description = description, AdminId = adminId, Latitude = latitude, Longitude = longitude }, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to create zone.", ct));
    }

    public async Task<(bool Ok, string? Error)> UpdateZoneAsync(
        string zoneId, string name, string location, string pincode, string? description, string status, string? adminId, double? latitude = null, double? longitude = null, CancellationToken ct = default)
    {
        using var response = await _http.PutAsJsonAsync($"api/zones/{Uri.EscapeDataString(zoneId)}",
            new { Name = name, Location = location, Pincode = pincode, Description = description, Status = status, AdminId = adminId, Latitude = latitude, Longitude = longitude }, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to update zone.", ct));
    }

    public async Task<bool> ToggleZoneStatusAsync(string zoneId, CancellationToken ct = default)
    {
        using var response = await _http.PatchAsync($"api/zones/{Uri.EscapeDataString(zoneId)}/toggle-status", null, ct);
        return response.IsSuccessStatusCode;
    }

    // Meter Commands & Bulk
    public async Task<(bool Ok, string? Error)> CreateMeterAsync(
        string? meterId, string ownerId, string zoneId, string tariffCategory, string address, double initialReading = 0, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/meters", new
        {
            MeterId = meterId,
            OwnerId = ownerId,
            ZoneId = zoneId,
            TariffCategory = tariffCategory,
            Address = address,
            InitialReading = initialReading
        }, ct);

        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to create meter.", ct));
    }

    public async Task<(bool Ok, string? Error)> UpdateMeterAsync(
        string meterId, string ownerId, string zoneId, string tariffCategory, string address, string status, CancellationToken ct = default)
    {
        using var response = await _http.PutAsJsonAsync($"api/meters/{Uri.EscapeDataString(meterId)}", new
        {
            OwnerId = ownerId,
            ZoneId = zoneId,
            TariffCategory = tariffCategory,
            Address = address,
            Status = status
        }, ct);

        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to update meter.", ct));
    }

    public async Task<bool> ToggleMeterStatusAsync(string meterId, CancellationToken ct = default)
    {
        using var response = await _http.PatchAsync($"api/meters/{Uri.EscapeDataString(meterId)}/toggle-status", null, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<BulkActionResultDto?> BulkDeactivateMetersAsync(IReadOnlyList<string> ids, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/meters/bulk-deactivate", new { Ids = ids }, ct);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<BulkActionResultDto>(cancellationToken: ct);
    }

    // Customer / User Commands & Bulk
    public async Task<(bool Ok, string? Error)> CreateCustomerAsync(
        string name, string email, string phone, string role, string? zoneId, string? initialPassword = null, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/customers", new
        {
            Name = name,
            Email = email,
            Phone = phone,
            Role = role,
            ZoneId = zoneId,
            InitialPassword = initialPassword
        }, ct);

        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to create user.", ct));
    }

    public async Task<(bool Ok, string? Error)> UpdateCustomerAsync(
        string userId, string name, string email, string phone, string? zoneId, string status, string? role = null, CancellationToken ct = default)
    {
        using var response = await _http.PutAsJsonAsync($"api/customers/{Uri.EscapeDataString(userId)}", new
        {
            Name = name,
            Email = email,
            Phone = phone,
            ZoneId = zoneId,
            Status = status,
            Role = role
        }, ct);

        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to update user.", ct));
    }

    public async Task<bool> ToggleCustomerStatusAsync(string userId, CancellationToken ct = default)
    {
        using var response = await _http.PatchAsync($"api/customers/{Uri.EscapeDataString(userId)}/toggle-status", null, ct);
        return response.IsSuccessStatusCode;
    }

    public async Task<BulkActionResultDto?> BulkDeactivateCustomersAsync(IReadOnlyList<string> ids, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/customers/bulk-deactivate", new { Ids = ids }, ct);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<BulkActionResultDto>(cancellationToken: ct);
    }

    // CSV Imports & Exports
    public Task<CsvImportPreviewDto?> PreviewMetersCsvAsync(Stream fileStream, string fileName, string? zoneId = null, CancellationToken ct = default) =>
        PreviewCsvImportAsync("meters", fileStream, fileName, zoneId, ct);

    public Task<CsvImportCommitResultDto?> CommitMetersCsvAsync(Stream fileStream, string fileName, bool importValidOnly = false, string? zoneId = null, CancellationToken ct = default) =>
        CommitCsvImportAsync("meters", fileStream, fileName, importValidOnly, zoneId, ct);

    public Task<CsvImportPreviewDto?> PreviewCustomersCsvAsync(Stream fileStream, string fileName, string? zoneId = null, CancellationToken ct = default) =>
        PreviewCsvImportAsync("customers", fileStream, fileName, zoneId, ct);

    public Task<CsvImportCommitResultDto?> CommitCustomersCsvAsync(Stream fileStream, string fileName, bool importValidOnly = false, string? zoneId = null, CancellationToken ct = default) =>
        CommitCsvImportAsync("customers", fileStream, fileName, importValidOnly, zoneId, ct);

    public async Task<CsvImportPreviewDto?> PreviewCsvImportAsync(string entity, Stream fileStream, string fileName, string? zoneId = null, CancellationToken ct = default)
    {
        using var content = new MultipartFormDataContent();
        using var fileContent = new StreamContent(fileStream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(fileContent, "file", fileName);

        var url = $"api/imports/{entity}{BuildQuery(("preview", "true"), ("zoneId", zoneId))}";
        using var response = await _http.PostAsync(url, content, ct);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<CsvImportPreviewDto>(cancellationToken: ct);
    }

    public async Task<CsvImportCommitResultDto?> CommitCsvImportAsync(string entity, Stream fileStream, string fileName, bool importValidOnly = false, string? zoneId = null, CancellationToken ct = default)
    {
        using var content = new MultipartFormDataContent();
        using var fileContent = new StreamContent(fileStream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(fileContent, "file", fileName);

        var url = $"api/imports/{entity}{BuildQuery(("preview", "false"), ("importValidOnly", importValidOnly ? "true" : "false"), ("zoneId", zoneId))}";
        using var response = await _http.PostAsync(url, content, ct);
        return await response.Content.ReadFromJsonAsync<CsvImportCommitResultDto>(cancellationToken: ct);
    }

    public async Task<byte[]> ExportMetersCsvAsync(string? zoneId = null, string? ownerId = null, string? status = null, string? q = null, CancellationToken ct = default) =>
        await _http.GetByteArrayAsync($"api/exports/meters{BuildQuery(("zoneId", zoneId), ("ownerId", ownerId), ("status", status), ("q", q))}", ct);

    public async Task<byte[]> ExportCustomersCsvAsync(string? zoneId = null, string? role = null, string? status = null, string? q = null, CancellationToken ct = default) =>
        await _http.GetByteArrayAsync($"api/exports/customers{BuildQuery(("zoneId", zoneId), ("role", role), ("status", status), ("q", q))}", ct);

    // Reports
    public Task<ConsumptionReportDto?> GetConsumptionReportAsync(
        string scope = "zone", string period = "month", string? zoneId = null, string? meterId = null, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default) =>
        GetOrNullAsync<ConsumptionReportDto>(
            $"api/reports/consumption{BuildQuery(("scope", scope), ("period", period), ("zoneId", zoneId), ("meterId", meterId), ("from", from?.ToString("yyyy-MM-dd")), ("to", to?.ToString("yyyy-MM-dd")), ("format", "json"))}", ct);

    public async Task<byte[]> DownloadConsumptionReportAsync(
        string scope = "zone", string period = "month", string? zoneId = null, string? meterId = null, DateOnly? from = null, DateOnly? to = null, string format = "csv", CancellationToken ct = default) =>
        await _http.GetByteArrayAsync(
            $"api/reports/consumption{BuildQuery(("scope", scope), ("period", period), ("zoneId", zoneId), ("meterId", meterId), ("from", from?.ToString("yyyy-MM-dd")), ("to", to?.ToString("yyyy-MM-dd")), ("format", format))}", ct);

    public async Task<byte[]> DownloadAuditLogsReportAsync(
        string? user = null, string? action = null, string? resource = null, string? status = null, DateOnly? from = null, DateOnly? to = null, string format = "csv", CancellationToken ct = default) =>
        await _http.GetByteArrayAsync(
            $"api/reports/audit-logs{BuildQuery(("user", user), ("action", action), ("resource", resource), ("status", status), ("from", from?.ToString("yyyy-MM-dd")), ("to", to?.ToString("yyyy-MM-dd")), ("format", format))}", ct);

    // Operations
    public async Task<(bool Ok, string? Error)> UpdateAlertStatusAsync(string alertId, string status, CancellationToken ct = default)
    {
        using var response = await _http.PatchAsJsonAsync($"api/alerts/{Uri.EscapeDataString(alertId)}/status", new { Status = status }, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to update alert status.", ct));
    }

    public async Task<(bool Ok, string? Error)> PayBillAsync(string billId, string? paymentReference = null, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync($"api/bills/{Uri.EscapeDataString(billId)}/pay", new { PaymentReference = paymentReference }, ct);
        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to process payment.", ct));
    }

    public async Task<(bool Ok, string? Error, GenerateBillResultDto? Result)> GenerateBillAsync(
        string meterId, string billingPeriod, DateOnly? fromDate = null, DateOnly? toDate = null, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/billing/generate",
            new { MeterId = meterId, BillingPeriod = billingPeriod, FromDate = fromDate, ToDate = toDate }, ct);
        if (response.IsSuccessStatusCode)
        {
            var res = await response.Content.ReadFromJsonAsync<GenerateBillResultDto>(cancellationToken: ct);
            return (true, null, res);
        }
        return (false, await ExtractErrorAsync(response, "Failed to generate bill.", ct), null);
    }

    public async Task<(bool Ok, string? Error, MockPaymentResultDto? Result)> MockPayBillAsync(
        string billId, string methodLabel, bool simulateFailure = false, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync($"api/bills/{Uri.EscapeDataString(billId)}/payments/mock",
            new { MethodLabel = methodLabel, SimulateFailure = simulateFailure }, ct);
        if (response.IsSuccessStatusCode)
        {
            var res = await response.Content.ReadFromJsonAsync<MockPaymentResultDto>(cancellationToken: ct);
            return (res?.Succeeded ?? false, res?.Error, res);
        }
        return (false, await ExtractErrorAsync(response, "Failed to process payment.", ct), null);
    }

    public async Task<IReadOnlyList<PaymentTransactionDto>> GetBillPaymentsAsync(string billId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<PaymentTransactionDto>>($"api/bills/{Uri.EscapeDataString(billId)}/payments", ct) ?? [];

    // Bulk Meter Commands (Phase 3)
    public async Task<(bool Ok, string? Error, BulkCommandSubmitResultDto? Result)> SubmitBulkCommandAsync(
        string commandType, IEnumerable<string> meterIds, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/meter-commands/bulk",
            new { CommandType = commandType, MeterIds = meterIds.ToList() }, ct);
        if (response.IsSuccessStatusCode)
        {
            var res = await response.Content.ReadFromJsonAsync<BulkCommandSubmitResultDto>(cancellationToken: ct);
            return (true, null, res);
        }
        return (false, await ExtractErrorAsync(response, "Failed to submit bulk command.", ct), null);
    }

    public async Task<IReadOnlyList<BulkCommandRequestDto>> GetBulkCommandRequestsAsync(CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<BulkCommandRequestDto>>("api/meter-commands", ct) ?? [];

    public Task<BulkCommandRequestDto?> GetBulkCommandRequestByIdAsync(string requestId, CancellationToken ct = default) =>
        GetOrNullAsync<BulkCommandRequestDto>($"api/meter-commands/{Uri.EscapeDataString(requestId)}", ct);

    public async Task<IReadOnlyList<MeterCommandDto>> GetBulkCommandItemsAsync(string requestId, CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<MeterCommandDto>>($"api/meter-commands/{Uri.EscapeDataString(requestId)}/commands", ct) ?? [];

    public async Task<(bool Ok, string? Error)> SaveZoneSettingsAsync(
        string? zoneId, double highConsumption, double lowConsumption, int abnormalFrequencyHours, int inactiveMeterDays, bool emailEnabled, bool smsEnabled, CancellationToken ct = default)
    {
        using var response = await _http.PutAsJsonAsync("api/settings/zone", new
        {
            ZoneId = zoneId,
            HighConsumption = highConsumption,
            LowConsumption = lowConsumption,
            AbnormalFrequencyHours = abnormalFrequencyHours,
            InactiveMeterDays = inactiveMeterDays,
            EmailEnabled = emailEnabled,
            SmsEnabled = smsEnabled
        }, ct);

        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to save zone settings.", ct));
    }

    public async Task<(bool Ok, string? Error)> SaveEnterpriseSettingsAsync(
        int dataRetentionYears, int autoLogoutMinutes, int auditRetentionYears, string timeZone, string language, string currency, bool emailEnabled, bool smsEnabled, CancellationToken ct = default)
    {
        using var response = await _http.PutAsJsonAsync("api/settings/enterprise", new
        {
            DataRetentionYears = dataRetentionYears,
            AutoLogoutMinutes = autoLogoutMinutes,
            AuditRetentionYears = auditRetentionYears,
            TimeZone = timeZone,
            Language = language,
            Currency = currency,
            EmailEnabled = emailEnabled,
            SmsEnabled = smsEnabled
        }, ct);

        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to save enterprise settings.", ct));
    }

    public async Task<(bool Ok, string? Error)> SaveUserNotificationPreferenceAsync(
        string? userId, bool emailEnabled, bool smsEnabled, CancellationToken ct = default)
    {
        using var response = await _http.PutAsJsonAsync("api/settings/notifications", new
        {
            UserId = userId,
            EmailEnabled = emailEnabled,
            SmsEnabled = smsEnabled
        }, ct);

        if (response.IsSuccessStatusCode) return (true, null);
        return (false, await ExtractErrorAsync(response, "Failed to save notification preferences.", ct));
    }
}

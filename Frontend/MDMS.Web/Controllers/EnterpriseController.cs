using MDMS.Web.DTOs;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;
using MDMS.Web.ViewModels.Enterprise;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize(Roles = "EnterpriseAdmin")]
public sealed class EnterpriseController(
    ZonesApiClient zonesClient,
    MdmsApiClient api,
    IConfiguration config) : Controller
{
    private const string OfflineMsg = "Backend API is unavailable. Start MDMS.API and click Retry.";

    [HttpGet]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        try
        {
            var data = await api.GetEnterpriseDashboardAsync(ct);
            var markers = await api.GetZoneMapSummaryAsync(ct);
            return View(new EnterpriseDashboardViewModel
            {
                Data = data,
                MapMarkers = markers,
                GoogleMapsApiKey = config["Maps:GoogleApiKey"]
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseDashboardViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> ZoneMapData(CancellationToken ct)
    {
        try
        {
            var markers = await api.GetZoneMapSummaryAsync(ct);
            return Json(markers);
        }
        catch (HttpRequestException)
        {
            return StatusCode(503, new { error = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Zones(
        string? q,
        string? status,
        string? sortBy,
        string? sortDir,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default)
    {
        try
        {
            var paged = await api.GetZonesPagedAsync(q, status, sortBy, sortDir, page, pageSize, ct);
            var allUsers = await api.GetCustomersAsync(ct: ct);
            var admins = allUsers
                .Where(u => u.Role.Contains("admin", StringComparison.OrdinalIgnoreCase))
                .ToList();

            return View(new ZoneListViewModel
            {
                Zones = paged?.Items ?? [],
                AvailableAdmins = admins,
                Search = q,
                SelectedStatus = status,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = paged?.Page ?? page,
                PageSize = paged?.PageSize ?? pageSize,
                TotalCount = paged?.TotalCount ?? 0
            });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneListViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateZone(
        string name, string location, string pincode, string? description, string? adminId,
        double? latitude, double? longitude, CancellationToken ct)
    {
        try
        {
            var (ok, err) = await api.CreateZoneAsync(name, location, pincode, description, adminId, latitude, longitude, ct);
            TempData[ok ? "Success" : "Error"] = ok
                ? $"Zone '{name}' created successfully."
                : (err ?? "Could not create zone.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Zones));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateZone(
        string zoneId, string name, string location, string pincode, string? description, string status, string? adminId,
        double? latitude, double? longitude, CancellationToken ct)
    {
        try
        {
            var (ok, err) = await api.UpdateZoneAsync(zoneId, name, location, pincode, description, status, adminId, latitude, longitude, ct);
            TempData[ok ? "Success" : "Error"] = ok
                ? $"Zone '{name}' updated."
                : (err ?? "Could not update zone.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Zones));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleZoneStatus(string zoneId, CancellationToken ct)
    {
        try
        {
            var ok = await api.ToggleZoneStatusAsync(zoneId, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "Zone status updated." : "Could not toggle zone status.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Zones));
    }

    [HttpGet]
    public async Task<IActionResult> ZoneDetails(string id, CancellationToken ct)
    {
        try
        {
            var zones = await zonesClient.GetZonesAsync(ct) ?? [];
            var zone = zones.FirstOrDefault(z => z.Id == id);
            var meters = await api.GetMetersAsync(zoneId: id, ct: ct);
            var users = await api.GetCustomersAsync(zoneId: id, ct: ct);

            return View(new EnterpriseZoneDetailsViewModel { Zone = zone, Meters = meters, Users = users });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseZoneDetailsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Meters(
        string? zoneId,
        string? status,
        string? q,
        string? sortBy,
        string? sortDir,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default)
    {
        try
        {
            var zones = await zonesClient.GetZonesAsync(ct) ?? [];
            var paged = await api.GetMetersPagedAsync(
                zoneId: zoneId, status: status, q: q, sortBy: sortBy, sortDir: sortDir, page: page, pageSize: pageSize, ct: ct);
            return View(new EnterpriseMetersViewModel
            {
                Zones = zones,
                Meters = paged?.Items ?? [],
                SelectedZoneId = zoneId,
                SelectedStatus = status,
                Search = q,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = paged?.Page ?? page,
                PageSize = paged?.PageSize ?? pageSize,
                TotalCount = paged?.TotalCount ?? 0
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseMetersViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> ExportMetersCsv(string? zoneId, string? status, string? q, CancellationToken ct)
    {
        try
        {
            var bytes = await api.ExportMetersCsvAsync(zoneId, null, status, q, ct);
            return File(bytes, "text/csv", $"enterprise-meters-{DateTime.UtcNow:yyyyMMdd}.csv");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
            return RedirectToAction(nameof(Meters));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkDeactivateMeters(List<string> selectedIds, CancellationToken ct)
    {
        if (selectedIds is null || selectedIds.Count == 0)
        {
            TempData["Error"] = "Select at least one meter to deactivate.";
            return RedirectToAction(nameof(Meters));
        }

        try
        {
            var result = await api.BulkDeactivateMetersAsync(selectedIds, ct);
            if (result is null)
                TempData["Error"] = "Bulk deactivation failed.";
            else
                TempData[result.SucceededCount > 0 ? "Success" : "Error"] =
                    $"Bulk deactivate completed: {result.SucceededCount} succeeded, {result.FailedCount} failed.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Meters));
    }

    [HttpGet]
    public async Task<IActionResult> Users(
        string? role,
        string? status,
        string? zoneId,
        string? q,
        string? sortBy,
        string? sortDir,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default)
    {
        try
        {
            var zones = await zonesClient.GetZonesAsync(ct) ?? [];
            var all = await api.GetCustomersAsync(ct: ct);
            var paged = await api.GetCustomersPagedAsync(
                zoneId: zoneId, role: role, status: status, q: q, sortBy: sortBy, sortDir: sortDir, page: page, pageSize: pageSize, ct: ct);

            var admins = all.Where(u => !u.Role.Equals("end-user", StringComparison.OrdinalIgnoreCase)).ToList();
            var consumers = all.Where(u => u.Role.Equals("end-user", StringComparison.OrdinalIgnoreCase)).ToList();
            var activeCount = all.Count(u => u.Status.Equals("Active", StringComparison.OrdinalIgnoreCase));

            return View(new EnterpriseUsersViewModel
            {
                Admins = admins,
                Consumers = consumers,
                PagedUsers = paged?.Items ?? [],
                Zones = zones,
                SelectedRole = role,
                SelectedStatus = status,
                SelectedZoneId = zoneId,
                Search = q,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = paged?.Page ?? page,
                PageSize = paged?.PageSize ?? pageSize,
                TotalCount = paged?.TotalCount ?? 0,
                ActiveCount = activeCount,
                InactiveCount = all.Count - activeCount
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseUsersViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAdminUser(
        string name, string email, string phone, string role, string? zoneId, string? initialPassword, CancellationToken ct)
    {
        // Enterprise manages admins/roles; customer creation stays with Zone Admin.
        if (string.Equals(role, "end-user", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Error"] = "Enterprise Admin cannot create End-User customers; Zone Admins onboard customers.";
            return RedirectToAction(nameof(Users));
        }

        try
        {
            var (ok, err) = await api.CreateCustomerAsync(name, email, phone, role, zoneId, initialPassword, ct);
            TempData[ok ? "Success" : "Error"] = ok ? $"Administrator '{name}' created." : (err ?? "Could not create user.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateUser(
        string userId, string name, string email, string phone, string? zoneId, string status, string role, CancellationToken ct)
    {
        try
        {
            var (ok, err) = await api.UpdateCustomerAsync(userId, name, email, phone, zoneId, status, role, ct);
            TempData[ok ? "Success" : "Error"] = ok ? $"User '{name}' updated." : (err ?? "Could not update user.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleUserStatus(string userId, CancellationToken ct)
    {
        try
        {
            var ok = await api.ToggleCustomerStatusAsync(userId, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "User status updated." : "Could not toggle user status.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkDeactivateUsers(List<string> selectedIds, CancellationToken ct)
    {
        if (selectedIds is null || selectedIds.Count == 0)
        {
            TempData["Error"] = "Select at least one user to deactivate.";
            return RedirectToAction(nameof(Users));
        }

        try
        {
            var result = await api.BulkDeactivateCustomersAsync(selectedIds, ct);
            if (result is null)
                TempData["Error"] = "Bulk deactivation failed.";
            else
                TempData[result.SucceededCount > 0 ? "Success" : "Error"] =
                    $"Bulk deactivate completed: {result.SucceededCount} succeeded, {result.FailedCount} failed.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Users));
    }

    [HttpGet]
    public async Task<IActionResult> ExportUsersCsv(string? role, string? status, string? zoneId, string? q, CancellationToken ct)
    {
        try
        {
            var bytes = await api.ExportCustomersCsvAsync(zoneId, role, status, q, ct);
            return File(bytes, "text/csv", $"enterprise-users-{DateTime.UtcNow:yyyyMMdd}.csv");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
            return RedirectToAction(nameof(Users));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Reports(
        string? zoneId = null,
        string period = "month",
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetEnterpriseDashboardAsync(ct);
            var zones = await zonesClient.GetZonesAsync(ct) ?? [];
            var report = await api.GetConsumptionReportAsync("enterprise", period, zoneId, null, from, to, ct);

            return View(new EnterpriseReportsViewModel
            {
                ZoneComparison = dash?.AverageConsumptionPerZone ?? [],
                Zones = zones,
                Report = report,
                SelectedZoneId = zoneId,
                SelectedPeriod = period,
                FromDate = from,
                ToDate = to
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseReportsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> ExportConsumptionReport(
        string? zoneId = null,
        string period = "month",
        DateOnly? from = null,
        DateOnly? to = null,
        string format = "csv",
        CancellationToken ct = default)
    {
        try
        {
            var bytes = await api.DownloadConsumptionReportAsync("enterprise", period, zoneId, null, from, to, format, ct);
            var contentType = format.Equals("pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "text/csv";
            var ext = format.Equals("pdf", StringComparison.OrdinalIgnoreCase) ? "pdf" : "csv";
            return File(bytes, contentType, $"enterprise-consumption-{period}.{ext}");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
            return RedirectToAction(nameof(Reports));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(
        string? zoneId,
        string? severity,
        string? status,
        string? q,
        string? sortBy,
        string? sortDir,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default)
    {
        try
        {
            var zones = await zonesClient.GetZonesAsync(ct) ?? [];
            var paged = await api.GetAlertsPagedAsync(
                zoneId: zoneId, severity: severity, status: status, q: q, sortBy: sortBy, sortDir: sortDir, page: page, pageSize: pageSize, ct: ct);

            return View(new EnterpriseAlertsViewModel
            {
                Zones = zones,
                Alerts = paged?.Items ?? [],
                SelectedZoneId = zoneId,
                SelectedSeverity = severity,
                SelectedStatus = status,
                Search = q,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = paged?.Page ?? page,
                PageSize = paged?.PageSize ?? pageSize,
                TotalCount = paged?.TotalCount ?? 0
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseAlertsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> AuditLogs(
        string? user,
        string? actionFilter,
        string? resource,
        string? status,
        DateOnly? from,
        DateOnly? to,
        string? sortBy,
        string? sortDir,
        int page = 1,
        int pageSize = 15,
        CancellationToken ct = default)
    {
        try
        {
            var paged = await api.GetAuditLogsPagedAsync(
                user: user, action: actionFilter, resource: resource, status: status, from: from, to: to, sortBy: sortBy, sortDir: sortDir, page: page, pageSize: pageSize, ct: ct);

            return View(new EnterpriseAuditLogsViewModel
            {
                Logs = paged?.Items ?? [],
                UserFilter = user,
                ActionFilter = actionFilter,
                ResourceFilter = resource,
                StatusFilter = status,
                FromFilter = from,
                ToFilter = to,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = paged?.Page ?? page,
                PageSize = paged?.PageSize ?? pageSize,
                TotalCount = paged?.TotalCount ?? 0
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseAuditLogsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> ExportAuditLogs(
        string? user,
        string? actionFilter,
        string? resource,
        string? status,
        DateOnly? from,
        DateOnly? to,
        string format = "csv",
        CancellationToken ct = default)
    {
        try
        {
            var bytes = await api.DownloadAuditLogsReportAsync(user, actionFilter, resource, status, from, to, format, ct);
            var contentType = format.Equals("pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "text/csv";
            var ext = format.Equals("pdf", StringComparison.OrdinalIgnoreCase) ? "pdf" : "csv";
            return File(bytes, contentType, $"mdms-audit-logs.{ext}");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
            return RedirectToAction(nameof(AuditLogs));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        try
        {
            var settings = await api.GetEnterpriseSettingsAsync(ct);
            return View(new EnterpriseSettingsViewModel { Settings = settings });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseSettingsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(
        int dataRetentionYears, int autoLogoutMinutes, int auditRetentionYears,
        string timeZone, string language, string currency,
        bool emailEnabled = false, bool smsEnabled = false, CancellationToken ct = default)
    {
        try
        {
            var (ok, err) = await api.SaveEnterpriseSettingsAsync(
                dataRetentionYears, autoLogoutMinutes, auditRetentionYears,
                timeZone, language, currency, emailEnabled, smsEnabled, ct);

            TempData[ok ? "Success" : "Error"] = ok
                ? "Enterprise configuration saved to database."
                : (err ?? "Could not save configuration.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateMeter(
        string? meterId, string zoneId, string ownerId, string tariffCategory, string address, double initialReading = 0, CancellationToken ct = default)
    {
        try
        {
            var (ok, err) = await api.CreateMeterAsync(meterId, ownerId, zoneId, tariffCategory, address, initialReading, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "Meter provisioned successfully." : (err ?? "Could not provision meter.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Meters));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMeter(
        string meterId, string zoneId, string ownerId, string tariffCategory, string address, string status, CancellationToken ct)
    {
        try
        {
            var (ok, err) = await api.UpdateMeterAsync(meterId, ownerId, zoneId, tariffCategory, address, status, ct);
            TempData[ok ? "Success" : "Error"] = ok ? $"Meter {meterId} updated." : (err ?? "Could not update meter.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Meters));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleMeterStatus(string meterId, CancellationToken ct)
    {
        try
        {
            var ok = await api.ToggleMeterStatusAsync(meterId, ct);
            TempData[ok ? "Success" : "Error"] = ok ? $"Meter {meterId} status updated." : "Could not toggle meter status.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Meters));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateAlertStatus(string alertId, string status, CancellationToken ct)
    {
        try
        {
            var (ok, err) = await api.UpdateAlertStatusAsync(alertId, status, ct);
            TempData[ok ? "Success" : "Error"] = ok ? $"Alert {alertId} marked as {status}." : (err ?? "Could not update alert.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Alerts));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateBill(string meterId, string billingPeriod, CancellationToken ct)
    {
        try
        {
            var (ok, err, result) = await api.GenerateBillAsync(meterId, billingPeriod, ct: ct);
            if (ok && result?.Bill is not null)
            {
                var alertNote = result.GeneratedAlert is not null
                    ? $" High-consumption alert {result.GeneratedAlert.Id} created."
                    : string.Empty;
                TempData["Success"] = $"Generated bill {result.Bill.Id} for {meterId} ({billingPeriod}): ₹{result.Bill.Amount:N2}.{alertNote}";
            }
            else
            {
                TempData["Error"] = err ?? "Could not generate bill.";
            }
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Meters));
    }

    [HttpGet]
    public async Task<IActionResult> BulkCommands(string? requestId = null, CancellationToken ct = default)
    {
        try
        {
            var meters = await api.GetMetersAsync(ct: ct);
            var requests = await api.GetBulkCommandRequestsAsync(ct);
            var activeId = !string.IsNullOrWhiteSpace(requestId) ? requestId : requests.FirstOrDefault()?.Id;
            var selectedReq = !string.IsNullOrWhiteSpace(activeId) ? await api.GetBulkCommandRequestByIdAsync(activeId, ct) : null;
            var items = !string.IsNullOrWhiteSpace(activeId) ? await api.GetBulkCommandItemsAsync(activeId, ct) : [];

            return View(new BulkCommandsViewModel
            {
                ScopeLabel = "Enterprise (All Zones)",
                AvailableMeters = meters,
                Requests = requests,
                SelectedRequest = selectedReq,
                Commands = items
            });
        }
        catch (HttpRequestException)
        {
            return View(new BulkCommandsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitBulkCommand(string commandType, List<string> selectedIds, CancellationToken ct)
    {
        if (selectedIds is null || selectedIds.Count == 0)
        {
            TempData["Error"] = "Select at least one meter to send a bulk command.";
            return RedirectToAction(nameof(BulkCommands));
        }
        try
        {
            var (ok, err, res) = await api.SubmitBulkCommandAsync(commandType, selectedIds, ct);
            if (ok && res?.Request is not null)
            {
                TempData["Success"] = $"Bulk command {res.Request.Id} ({res.Request.CommandType}) queued for {res.Request.TotalCount} meter(s).";
                return RedirectToAction(nameof(BulkCommands), new { requestId = res.Request.Id });
            }
            TempData["Error"] = err ?? "Failed to queue bulk command.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(BulkCommands));
    }
}

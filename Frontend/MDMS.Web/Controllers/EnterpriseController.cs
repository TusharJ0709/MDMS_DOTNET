using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;
using MDMS.Web.ViewModels.Enterprise;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class EnterpriseController(ZonesApiClient zonesClient, MdmsApiClient api) : Controller
{
    private const string OfflineMsg = "Backend API is unavailable. Start MDMS.API and click Retry.";

    [HttpGet]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        try
        {
            var data = await api.GetEnterpriseDashboardAsync(ct);
            return View(new EnterpriseDashboardViewModel { Data = data });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseDashboardViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Zones(CancellationToken ct)
    {
        try
        {
            var zones = await zonesClient.GetZonesAsync(ct) ?? [];
            return View(new ZoneListViewModel { Zones = zones });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneListViewModel { ErrorMessage = OfflineMsg });
        }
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
    public async Task<IActionResult> Meters(string? zoneId, string? status, string? q, CancellationToken ct)
    {
        try
        {
            var zones = await zonesClient.GetZonesAsync(ct) ?? [];
            var meters = await api.GetMetersAsync(zoneId: zoneId, status: status, q: q, ct: ct);
            return View(new EnterpriseMetersViewModel
            {
                Zones = zones,
                Meters = meters,
                SelectedZoneId = zoneId,
                SelectedStatus = status,
                Search = q
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseMetersViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Users(CancellationToken ct)
    {
        try
        {
            var all = await api.GetCustomersAsync(ct: ct);
            var admins = all.Where(u => !u.Role.Equals("end-user", StringComparison.OrdinalIgnoreCase)).ToList();
            var consumers = all.Where(u => u.Role.Equals("end-user", StringComparison.OrdinalIgnoreCase)).ToList();
            return View(new EnterpriseUsersViewModel { Admins = admins, Consumers = consumers });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseUsersViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Reports(string period = "month", CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetEnterpriseDashboardAsync(ct);
            return View(new EnterpriseReportsViewModel
            {
                ZoneComparison = dash?.AverageConsumptionPerZone ?? [],
                SelectedPeriod = period
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseReportsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(string? zoneId, string? severity, CancellationToken ct)
    {
        try
        {
            var zones = await zonesClient.GetZonesAsync(ct) ?? [];
            var alerts = await api.GetAlertsAsync(zoneId: zoneId, severity: severity, ct: ct);
            return View(new EnterpriseAlertsViewModel
            {
                Zones = zones,
                Alerts = alerts,
                SelectedZoneId = zoneId,
                SelectedSeverity = severity
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseAlertsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> AuditLogs(string? user, string? status, DateOnly? date, CancellationToken ct)
    {
        try
        {
            var logs = await api.GetAuditLogsAsync(user: user, status: status, date: date, ct: ct);
            return View(new EnterpriseAuditLogsViewModel
            {
                Logs = logs,
                UserFilter = user,
                StatusFilter = status,
                DateFilter = date
            });
        }
        catch (HttpRequestException)
        {
            return View(new EnterpriseAuditLogsViewModel { ErrorMessage = OfflineMsg });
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
    public IActionResult Settings(EnterpriseSettingsViewModel model)
    {
        model.StatusMessage = "Enterprise policies validated locally (Phase 1 preview only — no database changes saved).";
        return View(model);
    }
}
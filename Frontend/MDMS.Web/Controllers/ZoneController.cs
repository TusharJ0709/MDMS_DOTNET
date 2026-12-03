using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class ZoneController(MdmsApiClient api) : Controller
{
    private const string OfflineMsg = "Backend API is unavailable. Start MDMS.API and click Retry.";

    [HttpGet]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        try
        {
            var data = await api.GetZoneDashboardAsync(ct: ct);
            return View(new ZoneDashboardViewModel { Data = data });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneDashboardViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Meters(string? status, string? q, CancellationToken ct)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var meters = await api.GetMetersAsync(zoneId: dash?.ZoneId, status: status, q: q, ct: ct);
            return View(new ZoneMetersViewModel
            {
                ZoneName = dash?.ZoneName ?? "Assigned Zone",
                Meters = meters,
                SelectedStatus = status,
                Search = q
            });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneMetersViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> MeterDetails(string id, CancellationToken ct)
    {
        try
        {
            var meter = await api.GetMeterByIdAsync(id, ct);
            var readings = meter is not null ? await api.GetMeterReadingsAsync(meter.Id, ct: ct) : null;
            return View(new MeterDetailsViewModel { Meter = meter, Readings = readings, BackController = "Zone" });
        }
        catch (HttpRequestException)
        {
            return View(new MeterDetailsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Users(string? q, string? customerId, CancellationToken ct)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var customers = await api.GetCustomersAsync(zoneId: dash?.ZoneId, role: "end-user", q: q, ct: ct);
            var selected = !string.IsNullOrWhiteSpace(customerId)
                ? await api.GetCustomerByIdAsync(customerId, ct)
                : null;

            return View(new ZoneUsersViewModel
            {
                ZoneName = dash?.ZoneName ?? "Assigned Zone",
                Customers = customers,
                SelectedCustomer = selected,
                Search = q
            });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneUsersViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Reports(string? meterId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var meters = await api.GetMetersAsync(zoneId: dash?.ZoneId, ct: ct);
            var targetMeter = !string.IsNullOrWhiteSpace(meterId) ? meterId : meters.FirstOrDefault()?.Id;
            var readings = targetMeter is not null ? await api.GetMeterReadingsAsync(targetMeter, from, to, ct) : null;

            return View(new ZoneReportsViewModel
            {
                ZoneName = dash?.ZoneName ?? "Assigned Zone",
                Meters = meters,
                SelectedMeterId = targetMeter,
                FromDate = from,
                ToDate = to,
                Readings = readings
            });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneReportsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(string? severity, string? status, CancellationToken ct)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var alerts = await api.GetAlertsAsync(zoneId: dash?.ZoneId, severity: severity, status: status, ct: ct);
            return View(new ZoneAlertsViewModel
            {
                ZoneName = dash?.ZoneName ?? "Assigned Zone",
                Alerts = alerts,
                SelectedSeverity = severity,
                SelectedStatus = status
            });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneAlertsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var settings = await api.GetZoneSettingsAsync(dash?.ZoneId, ct);
            return View(new ZoneSettingsViewModel { ZoneName = dash?.ZoneName ?? "Assigned Zone", Settings = settings });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneSettingsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpPost]
    public IActionResult Settings(ZoneSettingsViewModel model)
    {
        model.StatusMessage = "Thresholds validated locally (Phase 1 preview only — no database changes saved).";
        return View(model);
    }
}
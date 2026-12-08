using System.Text;
using System.Text.Json;
using MDMS.Web.DTOs;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize(Roles = "ZoneAdmin")]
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
    public async Task<IActionResult> Meters(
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
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var paged = await api.GetMetersPagedAsync(
                zoneId: dash?.ZoneId,
                status: status,
                q: q,
                sortBy: sortBy,
                sortDir: sortDir,
                page: page,
                pageSize: pageSize,
                ct: ct);
            var customers = await api.GetCustomersAsync(zoneId: dash?.ZoneId, role: "end-user", ct: ct);

            CsvImportPreviewDto? preview = null;
            if (TempData["MeterImportPreview"] is string json && !string.IsNullOrWhiteSpace(json))
            {
                preview = JsonSerializer.Deserialize<CsvImportPreviewDto>(json);
                TempData.Keep("PendingMeterCsv");
            }

            return View(new ZoneMetersViewModel
            {
                ZoneId = dash?.ZoneId ?? string.Empty,
                ZoneName = dash?.ZoneName ?? "Assigned Zone",
                Meters = paged?.Items ?? [],
                ZoneCustomers = customers,
                SelectedStatus = status,
                Search = q,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = paged?.Page ?? page,
                PageSize = paged?.PageSize ?? pageSize,
                TotalCount = paged?.TotalCount ?? 0,
                ImportPreview = preview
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
    public async Task<IActionResult> Users(
        string? q,
        string? status,
        string? customerId,
        string? sortBy,
        string? sortDir,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var paged = await api.GetCustomersPagedAsync(
                zoneId: dash?.ZoneId,
                role: "end-user",
                status: status,
                q: q,
                sortBy: sortBy,
                sortDir: sortDir,
                page: page,
                pageSize: pageSize,
                ct: ct);
            var selected = !string.IsNullOrWhiteSpace(customerId)
                ? await api.GetCustomerByIdAsync(customerId, ct)
                : null;

            CsvImportPreviewDto? preview = null;
            if (TempData["CustomerImportPreview"] is string json && !string.IsNullOrWhiteSpace(json))
            {
                preview = JsonSerializer.Deserialize<CsvImportPreviewDto>(json);
                TempData.Keep("PendingCustomerCsv");
            }

            return View(new ZoneUsersViewModel
            {
                ZoneId = dash?.ZoneId ?? string.Empty,
                ZoneName = dash?.ZoneName ?? "Assigned Zone",
                Customers = paged?.Items ?? [],
                SelectedCustomer = selected,
                SelectedStatus = status,
                Search = q,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = paged?.Page ?? page,
                PageSize = paged?.PageSize ?? pageSize,
                TotalCount = paged?.TotalCount ?? 0,
                ImportPreview = preview
            });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneUsersViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Reports(
        string? meterId,
        string period = "month",
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var meters = await api.GetMetersAsync(zoneId: dash?.ZoneId, ct: ct);
            var targetMeter = !string.IsNullOrWhiteSpace(meterId) ? meterId : null;
            var readings = !string.IsNullOrWhiteSpace(targetMeter)
                ? await api.GetMeterReadingsAsync(targetMeter, from, to, ct)
                : null;
            var report = await api.GetConsumptionReportAsync(
                scope: string.IsNullOrWhiteSpace(targetMeter) ? "zone" : "meter",
                period: period,
                zoneId: dash?.ZoneId,
                meterId: targetMeter,
                from: from,
                to: to,
                ct: ct);

            return View(new ZoneReportsViewModel
            {
                ZoneId = dash?.ZoneId ?? string.Empty,
                ZoneName = dash?.ZoneName ?? "Assigned Zone",
                Meters = meters,
                SelectedMeterId = targetMeter,
                SelectedPeriod = period,
                FromDate = from,
                ToDate = to,
                Readings = readings,
                Report = report
            });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneReportsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> ExportConsumptionReport(
        string? meterId,
        string period = "month",
        DateOnly? from = null,
        DateOnly? to = null,
        string format = "csv",
        CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var scope = string.IsNullOrWhiteSpace(meterId) ? "zone" : "meter";
            var bytes = await api.DownloadConsumptionReportAsync(scope, period, dash?.ZoneId, meterId, from, to, format, ct);
            var contentType = format.Equals("pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "text/csv";
            var ext = format.Equals("pdf", StringComparison.OrdinalIgnoreCase) ? "pdf" : "csv";
            return File(bytes, contentType, $"zone-consumption-{period}.{ext}");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
            return RedirectToAction(nameof(Reports));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(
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
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var paged = await api.GetAlertsPagedAsync(
                zoneId: dash?.ZoneId,
                severity: severity,
                status: status,
                q: q,
                sortBy: sortBy,
                sortDir: sortDir,
                page: page,
                pageSize: pageSize,
                ct: ct);

            return View(new ZoneAlertsViewModel
            {
                ZoneName = dash?.ZoneName ?? "Assigned Zone",
                Alerts = paged?.Items ?? [],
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
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Settings(
        double highConsumption, double lowConsumption, int abnormalFrequencyHours, int inactiveMeterDays,
        bool emailEnabled = false, bool smsEnabled = false, CancellationToken ct = default)
    {
        try
        {
            var zoneId = User.FindFirst("zone_id")?.Value;
            var (ok, err) = await api.SaveZoneSettingsAsync(
                zoneId, highConsumption, lowConsumption, abnormalFrequencyHours, inactiveMeterDays, emailEnabled, smsEnabled, ct);

            TempData[ok ? "Success" : "Error"] = ok
                ? "Zone thresholds & notification settings saved."
                : (err ?? "Could not save zone settings.");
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
        string? meterId, string ownerId, string tariffCategory, string address, double initialReading = 0, CancellationToken ct = default)
    {
        try
        {
            var zoneId = User.FindFirst("zone_id")?.Value ?? string.Empty;
            var (ok, err) = await api.CreateMeterAsync(meterId, ownerId, zoneId, tariffCategory, address, initialReading, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "Meter provisioned successfully." : (err ?? "Could not create meter.");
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
        string meterId, string ownerId, string tariffCategory, string address, string status, CancellationToken ct)
    {
        try
        {
            var zoneId = User.FindFirst("zone_id")?.Value ?? string.Empty;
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
    public async Task<IActionResult> ExportMetersCsv(string? status, string? q, CancellationToken ct)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var bytes = await api.ExportMetersCsvAsync(dash?.ZoneId, null, status, q, ct);
            return File(bytes, "text/csv", $"zone-meters-{DateTime.UtcNow:yyyyMMdd}.csv");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
            return RedirectToAction(nameof(Meters));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PreviewMetersCsv(IFormFile csvFile, CancellationToken ct)
    {
        if (csvFile is null || csvFile.Length == 0)
        {
            TempData["Error"] = "Please select a CSV file to preview.";
            return RedirectToAction(nameof(Meters));
        }

        try
        {
            using var ms = new MemoryStream();
            await csvFile.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            ms.Position = 0;

            var preview = await api.PreviewMetersCsvAsync(ms, csvFile.FileName, ct: ct);
            if (preview is null)
            {
                TempData["Error"] = "Could not parse CSV file.";
                return RedirectToAction(nameof(Meters));
            }

            TempData["PendingMeterCsv"] = Convert.ToBase64String(bytes);
            TempData["MeterImportPreview"] = JsonSerializer.Serialize(preview);
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Meters));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CommitMetersCsv(bool importValidOnly = false, CancellationToken ct = default)
    {
        if (TempData["PendingMeterCsv"] is not string base64 || string.IsNullOrWhiteSpace(base64))
        {
            TempData["Error"] = "No pending CSV import found. Please upload the file again.";
            return RedirectToAction(nameof(Meters));
        }

        try
        {
            var bytes = Convert.FromBase64String(base64);
            using var ms = new MemoryStream(bytes);
            var result = await api.CommitMetersCsvAsync(ms, "meters.csv", importValidOnly, ct: ct);
            if (result is null)
            {
                TempData["Error"] = "CSV commit failed.";
            }
            else if (result.Succeeded)
            {
                TempData["Success"] = $"Imported {result.ImportedCount} meter(s) successfully." +
                    (result.FailedCount > 0 ? $" ({result.FailedCount} invalid row(s) skipped.)" : string.Empty);
            }
            else
            {
                TempData["Error"] = result.Error ?? "CSV import aborted due to validation errors.";
            }
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Meters));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCustomer(
        string name, string email, string phone, string? initialPassword, CancellationToken ct)
    {
        try
        {
            var zoneId = User.FindFirst("zone_id")?.Value;
            var (ok, err) = await api.CreateCustomerAsync(name, email, phone, "end-user", zoneId, initialPassword, ct);
            TempData[ok ? "Success" : "Error"] = ok ? $"Customer '{name}' registered." : (err ?? "Could not create customer.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateCustomer(
        string userId, string name, string email, string phone, string status, CancellationToken ct)
    {
        try
        {
            var zoneId = User.FindFirst("zone_id")?.Value;
            var (ok, err) = await api.UpdateCustomerAsync(userId, name, email, phone, zoneId, status, ct: ct);
            TempData[ok ? "Success" : "Error"] = ok ? $"Customer '{name}' updated." : (err ?? "Could not update customer.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleCustomerStatus(string userId, CancellationToken ct)
    {
        try
        {
            var ok = await api.ToggleCustomerStatusAsync(userId, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "Customer status updated." : "Could not toggle customer status.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkDeactivateCustomers(List<string> selectedIds, CancellationToken ct)
    {
        if (selectedIds is null || selectedIds.Count == 0)
        {
            TempData["Error"] = "Select at least one customer to deactivate.";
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
    public async Task<IActionResult> ExportCustomersCsv(string? status, string? q, CancellationToken ct)
    {
        try
        {
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var bytes = await api.ExportCustomersCsvAsync(dash?.ZoneId, "end-user", status, q, ct);
            return File(bytes, "text/csv", $"zone-customers-{DateTime.UtcNow:yyyyMMdd}.csv");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
            return RedirectToAction(nameof(Users));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PreviewCustomersCsv(IFormFile csvFile, CancellationToken ct)
    {
        if (csvFile is null || csvFile.Length == 0)
        {
            TempData["Error"] = "Please select a CSV file to preview.";
            return RedirectToAction(nameof(Users));
        }

        try
        {
            using var ms = new MemoryStream();
            await csvFile.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            ms.Position = 0;

            var preview = await api.PreviewCustomersCsvAsync(ms, csvFile.FileName, ct: ct);
            if (preview is null)
            {
                TempData["Error"] = "Could not parse CSV file.";
                return RedirectToAction(nameof(Users));
            }

            TempData["PendingCustomerCsv"] = Convert.ToBase64String(bytes);
            TempData["CustomerImportPreview"] = JsonSerializer.Serialize(preview);
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CommitCustomersCsv(bool importValidOnly = false, CancellationToken ct = default)
    {
        if (TempData["PendingCustomerCsv"] is not string base64 || string.IsNullOrWhiteSpace(base64))
        {
            TempData["Error"] = "No pending CSV import found. Please upload the file again.";
            return RedirectToAction(nameof(Users));
        }

        try
        {
            var bytes = Convert.FromBase64String(base64);
            using var ms = new MemoryStream(bytes);
            var result = await api.CommitCustomersCsvAsync(ms, "customers.csv", importValidOnly, ct: ct);
            if (result is null)
            {
                TempData["Error"] = "CSV commit failed.";
            }
            else if (result.Succeeded)
            {
                TempData["Success"] = $"Imported {result.ImportedCount} customer(s) successfully." +
                    (result.FailedCount > 0 ? $" ({result.FailedCount} invalid row(s) skipped.)" : string.Empty);
            }
            else
            {
                TempData["Error"] = result.Error ?? "CSV import aborted due to validation errors.";
            }
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult DownloadCsvErrorReport(string errorCsv)
    {
        var bytes = Encoding.UTF8.GetBytes(errorCsv ?? string.Empty);
        return File(bytes, "text/csv", $"import-errors-{DateTime.UtcNow:yyyyMMddHHmm}.csv");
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
            var dash = await api.GetZoneDashboardAsync(ct: ct);
            var meters = await api.GetMetersAsync(zoneId: dash?.ZoneId, ct: ct);
            var requests = await api.GetBulkCommandRequestsAsync(ct);
            var activeId = !string.IsNullOrWhiteSpace(requestId) ? requestId : requests.FirstOrDefault()?.Id;
            var selectedReq = !string.IsNullOrWhiteSpace(activeId) ? await api.GetBulkCommandRequestByIdAsync(activeId, ct) : null;
            var items = !string.IsNullOrWhiteSpace(activeId) ? await api.GetBulkCommandItemsAsync(activeId, ct) : [];

            return View(new BulkCommandsViewModel
            {
                ScopeLabel = dash?.ZoneName ?? "Assigned Zone",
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

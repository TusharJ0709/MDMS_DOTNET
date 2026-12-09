using MDMS.Web.Services.ApiClient;
using MDMS.Web.DTOs;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize(Roles = "EndUser")]
public sealed class EndUserController(MdmsApiClient api) : Controller
{
    private const string OfflineMsg = "Backend API is unavailable. Start MDMS.API and click Retry.";

    [HttpGet]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        try
        {
            var data = await api.GetEndUserDashboardAsync(ct: ct);
            return View(new EndUserDashboardViewModel { Data = data });
        }
        catch (HttpRequestException)
        {
            return View(new EndUserDashboardViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Bills(
        string? status,
        string? month,
        string? q,
        string? sortBy,
        string? sortDir,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetEndUserDashboardAsync(ct: ct);
            var meters = dash is not null ? await api.GetMetersAsync(ownerId: dash.CustomerId, ct: ct) : [];
            var paged = await api.GetBillsPagedAsync(
                userId: dash?.CustomerId,
                status: status,
                month: month,
                q: q,
                sortBy: sortBy,
                sortDir: sortDir,
                page: page,
                pageSize: pageSize,
                ct: ct);

            return View(new EndUserBillsViewModel
            {
                Bills = paged?.Items ?? [],
                AvailableMeters = meters,
                SelectedStatus = status,
                Month = month,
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
            return View(new EndUserBillsViewModel { SelectedStatus = status, ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> BillDetails(string id, CancellationToken ct)
    {
        try
        {
            var bill = await api.GetBillByIdAsync(id, ct);
            var payments = bill is not null ? await api.GetPaymentsAsync(id, ct) : [];
            return View(new EndUserBillDetailsViewModel { Bill = bill, Payments = payments });
        }
        catch (HttpRequestException)
        {
            return View(new EndUserBillDetailsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateBill(string meterId, string month, CancellationToken ct)
    {
        try
        {
            var (ok, result, error) = await api.GenerateBillAsync(meterId, month, ct);
            if (!ok || result?.Bill is null)
                TempData["Error"] = error ?? result?.Error ?? "Could not generate the bill.";
            else
                TempData["Success"] = result.HighConsumptionAlertCreated
                    ? $"Bill {result.Bill.Month} generated. A high-consumption alert was also recorded."
                    : $"Bill {result.Bill.Month} generated successfully.";
        }
        catch (HttpRequestException) { TempData["Error"] = OfflineMsg; }
        return RedirectToAction(nameof(Bills));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PayBill(string id, string method, CancellationToken ct)
    {
        try
        {
            var (ok, result, error) = await api.PayMockBillAsync(id, method, ct);
            if (!ok || result is null)
                TempData["Error"] = error ?? "Could not complete payment.";
            else if (result.Succeeded)
                TempData["Success"] = $"Simulated payment succeeded. Reference: {result.Transaction?.ReferenceNumber}";
            else
                TempData["Error"] = result.Error ?? "The simulated payment failed. The bill remains unpaid.";
        }
        catch (HttpRequestException) { TempData["Error"] = OfflineMsg; }
        return RedirectToAction(nameof(BillDetails), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> ConsumptionAlerts(CancellationToken ct)
    {
        try { return View(new EndUserConsumptionAlertsViewModel { Alerts = await api.GetHighConsumptionAlertsAsync(ct: ct) }); }
        catch (HttpRequestException) { return View(new EndUserConsumptionAlertsViewModel { ErrorMessage = OfflineMsg }); }
    }

    [HttpGet]
    public async Task<IActionResult> DownloadBillPdf(string id, CancellationToken ct)
    {
        try
        {
            var (bytes, fileName) = await api.DownloadBillPdfAsync(id, ct);
            if (bytes is null)
            {
                TempData["Error"] = "Could not download bill PDF.";
                return RedirectToAction(nameof(BillDetails), new { id });
            }
            return File(bytes, "application/pdf", fileName);
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
            return RedirectToAction(nameof(BillDetails), new { id });
        }
    }

    [HttpGet]
    public async Task<IActionResult> MeterData(
        string? meterId,
        string range = "month",
        DateOnly? from = null,
        DateOnly? to = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetEndUserDashboardAsync(ct: ct);
            var meters = dash is not null ? await api.GetMetersAsync(ownerId: dash.CustomerId, ct: ct) : [];
            var selectedMeter = meters.FirstOrDefault(meter =>
                !string.IsNullOrWhiteSpace(meterId) &&
                string.Equals(meter.Id, meterId, StringComparison.OrdinalIgnoreCase));
            PagedResultDto<DailyReadingDto>? pagedReadings = null;

            if (selectedMeter is not null)
            {
                pagedReadings = await api.GetMeterDailyReadingsPagedAsync(
                    selectedMeter.Id, from, to, sortBy, sortDir, page, pageSize, ct);
            }
            else
            {
                foreach (var candidate in meters
                    .OrderByDescending(meter => meter.LastReading > 0)
                    .ThenByDescending(meter => meter.LastReadingAt))
                {
                    var candidateReadings = await api.GetMeterDailyReadingsPagedAsync(
                        candidate.Id, from, to, sortBy, sortDir, page, pageSize, ct);
                    if (candidateReadings?.TotalCount > 0)
                    {
                        selectedMeter = candidate;
                        pagedReadings = candidateReadings;
                        break;
                    }
                }

                selectedMeter ??= meters
                    .OrderByDescending(meter => meter.LastReading > 0)
                    .ThenByDescending(meter => meter.LastReadingAt)
                    .FirstOrDefault();
            }

            var activeMeterId = selectedMeter?.Id ?? string.Empty;
            if (pagedReadings is null && !string.IsNullOrWhiteSpace(activeMeterId))
            {
                pagedReadings = await api.GetMeterDailyReadingsPagedAsync(
                    activeMeterId, from, to, sortBy, sortDir, page, pageSize, ct);
            }
            var report = !string.IsNullOrWhiteSpace(activeMeterId)
                ? await api.GetConsumptionReportAsync("meter", range, null, activeMeterId, from, to, ct)
                : null;

            return View(new EndUserMeterDataViewModel
            {
                MeterId = activeMeterId,
                AvailableMeters = meters,
                DailyReadings = pagedReadings?.Items ?? [],
                Report = report,
                SelectedRange = range,
                FromDate = from,
                ToDate = to,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = pagedReadings?.Page ?? page,
                PageSize = pagedReadings?.PageSize ?? pageSize,
                TotalCount = pagedReadings?.TotalCount ?? 0
            });
        }
        catch (HttpRequestException)
        {
            return View(new EndUserMeterDataViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(
        bool unreadOnly = false,
        string? q = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetEndUserDashboardAsync(ct: ct);
            var paged = await api.GetNotificationsPagedAsync(dash?.CustomerId, unreadOnly, q, sortBy, sortDir, page, pageSize, ct);
            var hasUnread = paged?.Items.Any(n => !n.Read) ?? false;
            if (!hasUnread && !unreadOnly)
            {
                var unreadCheck = await api.GetNotificationsPagedAsync(dash?.CustomerId, unreadOnly: true, page: 1, pageSize: 1, ct: ct);
                hasUnread = (unreadCheck?.TotalCount ?? 0) > 0;
            }

            return View(new EndUserAlertsViewModel
            {
                Notifications = paged?.Items ?? [],
                UnreadOnly = unreadOnly,
                Search = q,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = paged?.Page ?? page,
                PageSize = paged?.PageSize ?? pageSize,
                TotalCount = paged?.TotalCount ?? 0,
                HasUnread = hasUnread
            });
        }
        catch (HttpRequestException)
        {
            return View(new EndUserAlertsViewModel { UnreadOnly = unreadOnly, Search = q, ErrorMessage = OfflineMsg });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkNotificationRead(string id, bool unreadOnly = false, string? q = null, int page = 1, CancellationToken ct = default)
    {
        try
        {
            var ok = await api.MarkNotificationReadAsync(id, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "Notification marked as read." : "Could not mark notification read.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Alerts), new { unreadOnly, q, page });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllNotificationsRead(bool unreadOnly = false, string? q = null, CancellationToken ct = default)
    {
        try
        {
            var ok = await api.MarkAllNotificationsReadAsync(ct);
            TempData[ok ? "Success" : "Error"] = ok ? "All notifications marked as read." : "Could not mark notifications read.";
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(Alerts), new { unreadOnly, q, page = 1 });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveNotificationPreferences(
        bool emailEnabled = false, bool smsEnabled = false, string? returnAction = null, CancellationToken ct = default)
    {
        try
        {
            var userId = User.FindFirst("domain_user_id")?.Value;
            var (ok, err) = await api.SaveUserNotificationPreferenceAsync(userId, emailEnabled, smsEnabled, ct);
            TempData[ok ? "Success" : "Error"] = ok
                ? "Notification preferences saved."
                : (err ?? "Could not save preferences.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(string.IsNullOrWhiteSpace(returnAction) ? "Dashboard" : returnAction);
    }
}

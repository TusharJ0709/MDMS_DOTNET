using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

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
    public async Task<IActionResult> Bills(string? status, CancellationToken ct)
    {
        try
        {
            var dash = await api.GetEndUserDashboardAsync(ct: ct);
            var bills = await api.GetBillsAsync(userId: dash?.CustomerId, status: status, ct: ct);
            return View(new EndUserBillsViewModel { Bills = bills, SelectedStatus = status });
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
            return View(new EndUserBillDetailsViewModel { Bill = bill });
        }
        catch (HttpRequestException)
        {
            return View(new EndUserBillDetailsViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> MeterData(string? meterId, string range = "month", DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetEndUserDashboardAsync(ct: ct);
            var meters = dash is not null ? await api.GetMetersAsync(ownerId: dash.CustomerId, ct: ct) : [];
            var activeMeterId = !string.IsNullOrWhiteSpace(meterId) ? meterId : meters.FirstOrDefault()?.Id ?? string.Empty;
            var readings = !string.IsNullOrWhiteSpace(activeMeterId)
                ? await api.GetMeterReadingsAsync(activeMeterId, from, to, ct)
                : null;

            return View(new EndUserMeterDataViewModel
            {
                MeterId = activeMeterId,
                AvailableMeters = meters,
                Readings = readings,
                SelectedRange = range,
                FromDate = from,
                ToDate = to
            });
        }
        catch (HttpRequestException)
        {
            return View(new EndUserMeterDataViewModel { ErrorMessage = OfflineMsg });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(bool unreadOnly = false, CancellationToken ct = default)
    {
        try
        {
            var dash = await api.GetEndUserDashboardAsync(ct: ct);
            var notifications = await api.GetNotificationsAsync(dash?.CustomerId, unreadOnly, ct);
            return View(new EndUserAlertsViewModel { Notifications = notifications, UnreadOnly = unreadOnly });
        }
        catch (HttpRequestException)
        {
            return View(new EndUserAlertsViewModel { UnreadOnly = unreadOnly, ErrorMessage = OfflineMsg });
        }
    }
}
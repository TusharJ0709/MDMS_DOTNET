using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize(Roles = "EnterpriseAdmin,ZoneAdmin")]
public sealed class MeterCommandsController(MdmsApiClient api) : Controller
{
    private const string OfflineMessage = "The MDMS API is unavailable. Start the backend and try again.";

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        try
        {
            var meters = await api.GetMetersAsync(status: "Active", ct: ct);
            return View(new EndUserMeterCommandListViewModel { Meters = meters });
        }
        catch (HttpRequestException)
        {
            return View(new EndUserMeterCommandListViewModel { ErrorMessage = OfflineMessage });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(string[] meterIds, string commandType, CancellationToken ct)
    {
        try
        {
            var (ok, result, error) = await api.SubmitBulkMeterCommandAsync(meterIds, commandType, ct);
            if (!ok || result?.Request is null)
            {
                TempData["Error"] = error ?? result?.Error ?? "Could not submit the meter command.";
                return RedirectToAction(nameof(Index));
            }

            if (!result.Succeeded)
                TempData["Error"] = result.Error ?? "The request was saved but not all commands were queued.";

            return RedirectToAction(nameof(Details), new { requestId = result.Request.Id });
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMessage;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Details(string requestId, CancellationToken ct)
    {
        try
        {
            var request = await api.GetBulkMeterCommandAsync(requestId, ct);
            return View(new MeterCommandRequestViewModel { Request = request });
        }
        catch (HttpRequestException)
        {
            return View(new MeterCommandRequestViewModel { ErrorMessage = OfflineMessage });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryPending(string requestId, CancellationToken ct)
    {
        try
        {
            var (ok, error) = await api.RetryPendingMeterCommandsAsync(requestId, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "Pending commands were queued again." : error ?? "Could not retry pending commands.";
        }
        catch (HttpRequestException) { TempData["Error"] = OfflineMessage; }
        return RedirectToAction(nameof(Details), new { requestId });
    }
}

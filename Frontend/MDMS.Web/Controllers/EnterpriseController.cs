using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels.Enterprise;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class EnterpriseController(ZonesApiClient zonesClient) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Zones(CancellationToken cancellationToken)
    {
        try
        {
            var zones = await zonesClient.GetZonesAsync(cancellationToken) ?? [];
            return View(new ZoneListViewModel { Zones = zones });
        }
        catch (HttpRequestException)
        {
            return View(new ZoneListViewModel
            {
                ErrorMessage = "Unable to connect to the MDMS Backend API. Please ensure the API server is running."
            });
        }
    }
}
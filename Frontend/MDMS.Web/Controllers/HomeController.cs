using System.Diagnostics;
using System.Security.Claims;
using MDMS.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var role = User.FindFirstValue(ClaimTypes.Role);
            return role switch
            {
                "EnterpriseAdmin" => RedirectToAction("Dashboard", "Enterprise"),
                "ZoneAdmin" => RedirectToAction("Dashboard", "Zone"),
                _ => RedirectToAction("Dashboard", "EndUser")
            };
        }

        return Redirect("/login");
    }

    public IActionResult Privacy() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}

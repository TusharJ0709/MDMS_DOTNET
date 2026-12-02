using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class RoleSwitcherController : Controller
{
    public const string RoleCookieName = "MDMS.PreviewRole";

    [HttpGet]
    public IActionResult Switch(string role)
    {
        var normalizedRole = role switch
        {
            "EndUser" => "EndUser",
            "ZoneAdmin" => "ZoneAdmin",
            "EnterpriseAdmin" => "EnterpriseAdmin",
            _ => "EndUser"
        };

        Response.Cookies.Append(RoleCookieName, normalizedRole, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax
        });

        return normalizedRole switch
        {
            "EndUser" => RedirectToAction("Dashboard", "EndUser"),
            "ZoneAdmin" => RedirectToAction("Dashboard", "Zone"),
            "EnterpriseAdmin" => RedirectToAction("Dashboard", "Enterprise"),
            _ => RedirectToAction("Index", "Home")
        };
    }
}
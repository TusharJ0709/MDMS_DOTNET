using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class UtilityController : Controller
{
    [HttpGet]
    public new IActionResult StatusCode(int code) => code == 404 ? View("NotFound") : View("ServerError");

    [HttpGet("/404")]
    public new IActionResult NotFound() => View();

    [HttpGet("/500")]
    public IActionResult ServerError() => View();

    [HttpGet("/maintenance")]
    public IActionResult Maintenance() => View();

    [HttpGet("/access-denied")]
    public IActionResult AccessDenied() => View();
}

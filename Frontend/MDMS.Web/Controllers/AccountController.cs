using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels.Account;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class AccountController(MdmsApiClient apiClient) : Controller
{
    [HttpGet("/login")]
    public IActionResult Login() => View(new LoginViewModel());

    [HttpPost("/login")]
    public IActionResult Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        // Phase 1 UI-only prototype: redirect to active preview role dashboard
        return RedirectToAction("Switch", "RoleSwitcher", new { role = "EndUser" });
    }

    [HttpGet("/forgot-password")]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [HttpPost("/forgot-password")]
    public IActionResult ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        // Phase 1: display Check Your Email screen without sending email
        return RedirectToAction(nameof(CheckEmail), new { email = model.Email });
    }

    [HttpGet("/check-email")]
    public IActionResult CheckEmail(string? email)
    {
        ViewBag.Email = email ?? "user@mdms.local";
        return View();
    }

    [HttpGet("/reset-password/{token?}")]
    public IActionResult ResetPassword(string? token) =>
        View(new ResetPasswordViewModel { Token = token ?? "preview-token" });

    [HttpPost("/reset-password/{token?}")]
    public IActionResult ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        return RedirectToAction(nameof(PasswordUpdated));
    }

    [HttpGet("/password-updated")]
    public IActionResult PasswordUpdated() => View();

    [HttpGet]
    public async Task<IActionResult> ProfileSettings(CancellationToken ct)
    {
        try
        {
            var customers = await apiClient.GetCustomersAsync(ct: ct);
            var sampleUser = customers.FirstOrDefault();
            var prefs = sampleUser is not null
                ? await apiClient.GetUserNotificationPreferencesAsync(sampleUser.Id, ct)
                : null;

            return View(new ProfileSettingsViewModel
            {
                Name = sampleUser?.Name ?? "Ananya Rao",
                Email = sampleUser?.Email ?? "ananya.rao@mdms.local",
                Phone = sampleUser?.Phone ?? "+91 98450 12345",
                Role = Request.Cookies["MDMS.PreviewRole"] ?? "EndUser",
                EmailEnabled = prefs?.EmailEnabled ?? true,
                SmsEnabled = prefs?.SmsEnabled ?? false
            });
        }
        catch (HttpRequestException)
        {
            return View(new ProfileSettingsViewModel
            {
                ErrorMessage = "Backend API unavailable. Showing default profile preview values."
            });
        }
    }

    [HttpPost]
    public IActionResult ProfileSettings(ProfileSettingsViewModel model)
    {
        model.StatusMessage = "Validation passed (Phase 1 preview only — changes are not persisted to PostgreSQL).";
        return View(model);
    }
}
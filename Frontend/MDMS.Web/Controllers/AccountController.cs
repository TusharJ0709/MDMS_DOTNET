using System.Security.Claims;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class AccountController(MdmsApiClient apiClient) : Controller
{
    private const string OfflineMsg = "Backend API is unavailable. Start MDMS.API and try again.";

    [HttpGet("/login")]
    [HttpGet("/Account/Login")]
    public IActionResult Login()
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
        return View(new LoginViewModel());
    }

    [HttpPost("/login")]
    [HttpPost("/Account/Login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);

        try
        {
            var (auth, setCookies) = await apiClient.LoginWithCookiesAsync(model.Email, model.Password, ct);
            if (auth is null)
            {
                ModelState.AddModelError(string.Empty, "Invalid email/password or your account doesn't exist.");
                return View(model);
            }

            foreach (var setCookie in setCookies)
                Response.Headers.Append("Set-Cookie", setCookie);

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, auth.User.Id),
                new("domain_user_id", auth.User.Id),
                new(ClaimTypes.Name, auth.User.FullName),
                new(ClaimTypes.Email, auth.User.Email),
                new(ClaimTypes.Role, auth.User.Role)
            };
            if (!string.IsNullOrWhiteSpace(auth.User.ZoneId))
                claims.Add(new Claim("zone_id", auth.User.ZoneId));

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme,
                ClaimTypes.Name,
                ClaimTypes.Role);

            var props = new AuthenticationProperties
            {
                IsPersistent = model.RememberMe,
                ExpiresUtc = auth.ExpiresAtUtc
            };
            var tokens = new List<AuthenticationToken>
            {
                new() { Name = "access_token", Value = auth.AccessToken },
                new() { Name = "expires_at", Value = auth.ExpiresAtUtc.ToString("O") }
            };
            if (!string.IsNullOrWhiteSpace(auth.RefreshToken))
                tokens.Add(new AuthenticationToken { Name = "refresh_token", Value = auth.RefreshToken });
            props.StoreTokens(tokens);

            Response.Cookies.Delete(RoleSwitcherController.RoleCookieName);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                props);

            return auth.User.Role switch
            {
                "EnterpriseAdmin" => RedirectToAction("Dashboard", "Enterprise"),
                "ZoneAdmin" => RedirectToAction("Dashboard", "Zone"),
                _ => RedirectToAction("Dashboard", "EndUser")
            };
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError(string.Empty, OfflineMsg);
            return View(model);
        }
    }

    [HttpPost("/logout")]
    [HttpPost("/Account/Logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var refreshCookie = Request.Cookies["mdms_refresh_token"] ?? await HttpContext.GetTokenAsync("refresh_token");
        try
        {
            await apiClient.LogoutAsync(refreshCookie, ct);
        }
        catch
        {
            // Ensure local browser logout always completes even if backend is unreachable
        }

        Response.Cookies.Delete("mdms_refresh_token", new CookieOptions { Path = "/" });
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        Response.Cookies.Delete(RoleSwitcherController.RoleCookieName);
        return Redirect("/login");
    }

    [HttpGet("/forgot-password")]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [HttpPost("/forgot-password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            var (ok, err) = await apiClient.ForgotPasswordAsync(model.Email, ct);
            if (!ok)
            {
                ModelState.AddModelError(string.Empty, err ?? "Unable to process password reset request.");
                return View(model);
            }
            return RedirectToAction(nameof(CheckEmail), new { email = model.Email });
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError(string.Empty, OfflineMsg);
            return View(model);
        }
    }

    [HttpGet("/check-email")]
    public IActionResult CheckEmail(string? email)
    {
        ViewBag.Email = email ?? string.Empty;
        return View();
    }

    [HttpGet("/reset-password")]
    public IActionResult ResetPassword(string? email, string? token) =>
        View(new ResetPasswordViewModel { Email = email ?? string.Empty, Token = token ?? string.Empty });

    [HttpPost("/reset-password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);
        try
        {
            var (ok, err) = await apiClient.ResetPasswordAsync(model.Email, model.Token, model.NewPassword, ct);
            if (!ok)
            {
                ModelState.AddModelError(string.Empty, err ?? "Unable to reset password.");
                return View(model);
            }
            if (User.Identity?.IsAuthenticated == true)
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                Response.Cookies.Delete(RoleSwitcherController.RoleCookieName);
            }
            return RedirectToAction(nameof(PasswordUpdated));
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError(string.Empty, OfflineMsg);
            return View(model);
        }
    }

    [HttpGet("/password-updated")]
    public IActionResult PasswordUpdated() => View();

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> ProfileSettings(CancellationToken ct)
    {
        return View(await LoadProfileViewModelAsync(ct));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(string name, string phone, CancellationToken ct)
    {
        try
        {
            var (ok, err) = await apiClient.UpdateProfileAsync(name, phone, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "Profile details updated." : (err ?? "Could not update profile.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(ProfileSettings));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
        {
            TempData["Error"] = "Current password and new password are required.";
            return RedirectToAction(nameof(ProfileSettings));
        }

        if (newPassword != confirmPassword)
        {
            TempData["Error"] = "New password and confirmation do not match.";
            return RedirectToAction(nameof(ProfileSettings));
        }

        try
        {
            var (ok, err) = await apiClient.ChangePasswordAsync(currentPassword, newPassword, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "Password changed successfully." : (err ?? "Password change failed.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(ProfileSettings));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveNotificationPreferences(bool emailEnabled = false, bool smsEnabled = false, CancellationToken ct = default)
    {
        try
        {
            var userId = User.FindFirstValue("domain_user_id") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
            var (ok, err) = await apiClient.SaveUserNotificationPreferenceAsync(userId, emailEnabled, smsEnabled, ct);
            TempData[ok ? "Success" : "Error"] = ok ? "Notification preferences saved." : (err ?? "Could not save preferences.");
        }
        catch (HttpRequestException)
        {
            TempData["Error"] = OfflineMsg;
        }
        return RedirectToAction(nameof(ProfileSettings));
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> HeaderNotifications(CancellationToken ct)
    {
        try
        {
            var items = await apiClient.GetNotificationsAsync(ct: ct);
            var unreadCount = items.Count(n => !n.Read);
            return Json(new { unreadCount, items = items.Take(5) });
        }
        catch
        {
            return Json(new { unreadCount = 0, items = Array.Empty<object>() });
        }
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkHeaderNotificationRead(string id, string? returnUrl, CancellationToken ct)
    {
        try { await apiClient.MarkNotificationReadAsync(id, ct); } catch { }
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);
        return RedirectToAction("Index", "Home");
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllHeaderNotificationsRead(string? returnUrl, CancellationToken ct)
    {
        try { await apiClient.MarkAllNotificationsReadAsync(ct); } catch { }
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);
        return RedirectToAction("Index", "Home");
    }

    private async Task<ProfileSettingsViewModel> LoadProfileViewModelAsync(CancellationToken ct)
    {
        try
        {
            var profile = await apiClient.GetProfileAsync(ct);
            var prefs = await apiClient.GetUserNotificationPreferencesAsync(profile?.Id, ct);

            return new ProfileSettingsViewModel
            {
                Name = profile?.Name ?? User.Identity?.Name ?? string.Empty,
                Email = profile?.Email ?? User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                Phone = profile?.Phone ?? string.Empty,
                Role = profile?.Role ?? User.FindFirstValue(ClaimTypes.Role) ?? string.Empty,
                ZoneName = profile?.ZoneName,
                EmailEnabled = prefs?.EmailEnabled ?? true,
                SmsEnabled = prefs?.SmsEnabled ?? false
            };
        }
        catch (HttpRequestException)
        {
            return new ProfileSettingsViewModel
            {
                Name = User.Identity?.Name ?? string.Empty,
                Email = User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                Role = User.FindFirstValue(ClaimTypes.Role) ?? string.Empty,
                ErrorMessage = OfflineMsg
            };
        }
    }
}

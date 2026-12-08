using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController(
    IAuthService authService,
    IEmailSenderService emailSender,
    IOperationsCommandService operationsCommandService,
    IConfiguration config) : ControllerBase
{
    public const string RefreshCookieName = "mdms_refresh_token";

    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponseDto>> Login([FromBody] LoginRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest("Email and password are required.");

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await authService.LoginAsync(request, ip, ct);
        if (result is null)
            return Unauthorized(new ProblemDetails
            {
                Title = "Authentication failed",
                Detail = "Invalid email/password or your account has been deactivated."
            });

        if (!string.IsNullOrWhiteSpace(result.RefreshToken) && result.RefreshTokenExpiresAtUtc.HasValue)
            SetRefreshCookie(result.RefreshToken, result.RefreshTokenExpiresAtUtc.Value);

        return Ok(result);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponseDto>> Refresh([FromBody] RefreshTokenRequestDto? request, CancellationToken ct)
    {
        var rawToken = Request.Cookies[RefreshCookieName];
        if (string.IsNullOrWhiteSpace(rawToken))
            rawToken = request?.RefreshToken;

        if (string.IsNullOrWhiteSpace(rawToken))
        {
            ClearRefreshCookie();
            return Unauthorized(new ProblemDetails { Title = "Refresh failed", Detail = "Refresh token is missing." });
        }

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var res = await authService.RefreshAsync(rawToken, ip, ct);
        if (!res.Succeeded || res.Auth is null)
        {
            ClearRefreshCookie();
            return Unauthorized(new ProblemDetails { Title = "Refresh failed", Detail = res.Error ?? "Invalid refresh token." });
        }

        if (!string.IsNullOrWhiteSpace(res.Auth.RefreshToken) && res.Auth.RefreshTokenExpiresAtUtc.HasValue)
            SetRefreshCookie(res.Auth.RefreshToken, res.Auth.RefreshTokenExpiresAtUtc.Value);

        return Ok(res.Auth);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequestDto? request, CancellationToken ct)
    {
        var rawToken = Request.Cookies[RefreshCookieName];
        if (string.IsNullOrWhiteSpace(rawToken))
            rawToken = request?.RefreshToken;

        await authService.RevokeRefreshTokenAsync(rawToken, "User logout", ct);
        ClearRefreshCookie();
        return Ok(new { message = "Logged out." });
    }

    private void SetRefreshCookie(string rawToken, DateTime expiresAtUtc)
    {
        Response.Cookies.Append(RefreshCookieName, rawToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/",
            Expires = new DateTimeOffset(DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc))
        });
    }

    private void ClearRefreshCookie()
    {
        Response.Cookies.Delete(RefreshCookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/"
        });
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
            return BadRequest("Email is required.");

        var token = await authService.GeneratePasswordResetTokenAsync(request.Email, ct);
        if (!string.IsNullOrEmpty(token))
        {
            var frontendBase = (config["Frontend:BaseUrl"] ?? "http://localhost:5095").TrimEnd('/');
            var link = $"{frontendBase}/reset-password?email={Uri.EscapeDataString(request.Email)}&token={Uri.EscapeDataString(token)}";
            try
            {
                await emailSender.SendPasswordResetEmailAsync(request.Email, request.Email, link, ct);
            }
            catch (Exception)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
                {
                    Title = "Email delivery failed",
                    Detail = "Unable to send password reset email. Verify SMTP settings (e.g. smtp4dev on 127.0.0.1:2525) and check MDMS.API logs."
                });
            }
        }

        // Always return 200 OK to prevent email enumeration
        return Ok(new { message = "If an active account exists for this email, password reset instructions have been sent." });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequestDto request, CancellationToken ct)
    {
        var (succeeded, errors) = await authService.ResetPasswordAsync(request, ct);
        if (!succeeded)
            return BadRequest(new ProblemDetails
            {
                Title = "Password reset failed",
                Detail = string.Join(" ", errors)
            });

        return Ok(new { message = "Password has been updated successfully." });
    }
    [HttpPost("change-password")]
[Authorize(Policy = "AuthenticatedUser")]
public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequestDto request, CancellationToken ct)
{
    var result = await operationsCommandService.ChangeMyPasswordAsync(request.CurrentPassword, request.NewPassword, ct);
    return result.Succeeded
        ? Ok(new { message = "Password changed successfully." })
        : BadRequest(new ProblemDetails { Title = "Password change failed", Detail = result.Error });
}
}
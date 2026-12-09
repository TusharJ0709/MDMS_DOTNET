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
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(LoginResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponseDto>> Login([FromBody] LoginRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest("Email and password are required.");

        var result = await authService.LoginAsync(request, ct);
        if (result is null)
            return Unauthorized(new ProblemDetails
            {
                Title = "Authentication failed",
                Detail = "Invalid email/password or your account has been deactivated."
            });

        return Ok(result);
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
            return BadRequest("Email is required.");

        var email = request.Email.Trim();
        var token = await authService.GeneratePasswordResetTokenAsync(email, ct);
        if (!string.IsNullOrEmpty(token))
        {
            var frontendBase = (config["Frontend:BaseUrl"] ?? "http://localhost:5095").TrimEnd('/');
            var link = $"{frontendBase}/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
            try
            {
                await emailSender.SendPasswordResetEmailAsync(email, email, link, ct);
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

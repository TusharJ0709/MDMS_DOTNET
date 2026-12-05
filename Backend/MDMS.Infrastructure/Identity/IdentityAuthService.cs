using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Identity;

public sealed class IdentityAuthService(
    UserManager<ApplicationUser> userManager,
    JwtTokenGenerator jwtGenerator,
    ApplicationDbContext db) : IAuthService
{
    public async Task<LoginResponseDto?> LoginAsync(LoginRequestDto request, CancellationToken ct = default)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
            return null;

        // Block deactivated accounts at authentication time
        if (!user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
            return null;

        var valid = await userManager.CheckPasswordAsync(user, request.Password);
        if (!valid)
            return null;

        var (token, expiresAt) = jwtGenerator.Generate(user);

        db.AuditLogs.Add(new AuditLog
        {
            Id = $"LOG-{Guid.NewGuid():N}"[..14].ToUpperInvariant(),
            Timestamp = DateTime.UtcNow,
            UserId = user.DomainUserId ?? user.Id,
            UserName = user.FullName,
            Action = "User Login",
            Resource = "Auth/JWT",
            Status = "Success"
        });
        await db.SaveChangesAsync(ct);

        return new LoginResponseDto(
            token,
            expiresAt,
            new AuthUserProfileDto(
                user.DomainUserId ?? user.Id,
                user.FullName,
                user.Email ?? request.Email,
                user.Role,
                user.ZoneId,
                user.Status));
    }

    public async Task<string?> GeneratePasswordResetTokenAsync(string email, CancellationToken ct = default)
    {
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null || !user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
            return null;

        return await userManager.GeneratePasswordResetTokenAsync(user);
    }

    public async Task<(bool Succeeded, IEnumerable<string> Errors)> ResetPasswordAsync(ResetPasswordRequestDto request, CancellationToken ct = default)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
            return (false, ["Invalid reset request or account is deactivated."]);

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        return (result.Succeeded, result.Errors.Select(e => e.Description));
    }

    public async Task<(bool Succeeded, IEnumerable<string> Errors)> ChangePasswordAsync(string userId, ChangePasswordRequestDto request, CancellationToken ct = default)
    {
        var user = await userManager.Users.FirstOrDefaultAsync(u => u.Id == userId || u.DomainUserId == userId, ct);
        if (user is null)
            return (false, ["User account not found."]);

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        return (result.Succeeded, result.Errors.Select(e => e.Description));
    }
}
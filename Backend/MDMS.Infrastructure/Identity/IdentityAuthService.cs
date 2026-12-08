using System.Security.Cryptography;
using System.Text;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MDMS.Infrastructure.Identity;

public sealed class IdentityAuthService(
    UserManager<ApplicationUser> userManager,
    JwtTokenGenerator jwtGenerator,
    ApplicationDbContext db,
    IConfiguration config) : IAuthService
{
    public Task<LoginResponseDto?> LoginAsync(LoginRequestDto request, CancellationToken ct = default) =>
        LoginAsync(request, null, ct);

    public async Task<LoginResponseDto?> LoginAsync(LoginRequestDto request, string? ipAddress, CancellationToken ct = default)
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
        var (rawRefresh, refreshHash, refreshExpiresAt) = CreateRefreshTokenPair();

        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid().ToString("N"),
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAt = refreshExpiresAt,
            CreatedAt = DateTime.UtcNow,
            CreatedByIp = ipAddress
        });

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
                user.Status),
            rawRefresh,
            refreshExpiresAt);
    }

    public async Task<RefreshTokenResultDto> RefreshAsync(string rawRefreshToken, string? ipAddress, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
            return new RefreshTokenResultDto(false, "Refresh token is required.", null);

        var now = DateTime.UtcNow;
        var hash = HashToken(rawRefreshToken.Trim());
        var existing = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (existing is null)
            return new RefreshTokenResultDto(false, "Invalid refresh token.", null);

        // Reuse detection: if an already-revoked token is replayed, revoke all active tokens for this user
        if (existing.RevokedAt is not null)
        {
            var activeTokens = await db.RefreshTokens
                .Where(t => t.UserId == existing.UserId && t.RevokedAt == null)
                .ToListAsync(ct);

            foreach (var active in activeTokens)
            {
                active.RevokedAt = now;
                active.RevokedReason = "Refresh token reuse detected";
            }

            await db.SaveChangesAsync(ct);
            return new RefreshTokenResultDto(false, "Refresh token reuse detected.", null);
        }

        if (existing.ExpiresAt <= now)
            return new RefreshTokenResultDto(false, "Refresh token expired.", null);

        var user = await userManager.FindByIdAsync(existing.UserId);
        if (user is null
            || !user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase)
            || (user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow))
        {
            return new RefreshTokenResultDto(false, "User account is inactive or locked.", null);
        }

        var (newRawRefresh, newHash, newRefreshExpiresAt) = CreateRefreshTokenPair();
        existing.RevokedAt = now;
        existing.ReplacedByTokenHash = newHash;
        existing.RevokedReason = "Rotated";

        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid().ToString("N"),
            UserId = user.Id,
            TokenHash = newHash,
            ExpiresAt = newRefreshExpiresAt,
            CreatedAt = now,
            CreatedByIp = ipAddress
        });

        var (accessToken, accessExpiresAt) = jwtGenerator.Generate(user);
        await db.SaveChangesAsync(ct);

        var auth = new LoginResponseDto(
            accessToken,
            accessExpiresAt,
            new AuthUserProfileDto(
                user.DomainUserId ?? user.Id,
                user.FullName,
                user.Email ?? string.Empty,
                user.Role,
                user.ZoneId,
                user.Status),
            newRawRefresh,
            newRefreshExpiresAt);

        return new RefreshTokenResultDto(true, null, auth);
    }

    public async Task RevokeRefreshTokenAsync(string? rawRefreshToken, string reason = "User logout", CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
            return;

        var hash = HashToken(rawRefreshToken.Trim());
        var existing = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (existing is null || existing.RevokedAt is not null)
            return;

        existing.RevokedAt = DateTime.UtcNow;
        existing.RevokedReason = reason;
        await db.SaveChangesAsync(ct);
    }

    private (string RawToken, string TokenHash, DateTime ExpiresAtUtc) CreateRefreshTokenPair()
    {
        var days = int.TryParse(config["Jwt:RefreshTokenDays"], out var d) && d > 0 ? d : 7;
        var rawToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        return (rawToken, HashToken(rawToken), DateTime.UtcNow.AddDays(days));
    }

    public static string HashToken(string rawToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(bytes);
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
using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IAuthService
{
    Task<LoginResponseDto?> LoginAsync(LoginRequestDto request, CancellationToken ct = default);
    Task<LoginResponseDto?> LoginAsync(LoginRequestDto request, string? ipAddress, CancellationToken ct = default);
    Task<RefreshTokenResultDto> RefreshAsync(string rawRefreshToken, string? ipAddress, CancellationToken ct = default);
    Task RevokeRefreshTokenAsync(string? rawRefreshToken, string reason = "User logout", CancellationToken ct = default);
    Task<string?> GeneratePasswordResetTokenAsync(string email, CancellationToken ct = default);
    Task<(bool Succeeded, IEnumerable<string> Errors)> ResetPasswordAsync(ResetPasswordRequestDto request, CancellationToken ct = default);
    Task<(bool Succeeded, IEnumerable<string> Errors)> ChangePasswordAsync(string userId, ChangePasswordRequestDto request, CancellationToken ct = default);
}
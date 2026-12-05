using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IAuthService
{
    Task<LoginResponseDto?> LoginAsync(LoginRequestDto request, CancellationToken ct = default);
    Task<string?> GeneratePasswordResetTokenAsync(string email, CancellationToken ct = default);
    Task<(bool Succeeded, IEnumerable<string> Errors)> ResetPasswordAsync(ResetPasswordRequestDto request, CancellationToken ct = default);
    Task<(bool Succeeded, IEnumerable<string> Errors)> ChangePasswordAsync(string userId, ChangePasswordRequestDto request, CancellationToken ct = default);
}
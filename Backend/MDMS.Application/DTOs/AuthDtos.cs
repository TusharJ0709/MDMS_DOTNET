namespace MDMS.Application.DTOs;

public sealed record LoginRequestDto(string Email, string Password);

public sealed record AuthUserProfileDto(
    string Id,
    string FullName,
    string Email,
    string Role,
    string? ZoneId,
    string Status);

public sealed record LoginResponseDto(
    string AccessToken,
    DateTime ExpiresAtUtc,
    AuthUserProfileDto User,
    string? RefreshToken = null,
    DateTime? RefreshTokenExpiresAtUtc = null);

public sealed record RefreshTokenRequestDto(string? RefreshToken = null);

public sealed record RefreshTokenResultDto(
    bool Succeeded,
    string? Error,
    LoginResponseDto? Auth);

public sealed record ForgotPasswordRequestDto(string Email);

public sealed record ResetPasswordRequestDto(
    string Email,
    string Token,
    string NewPassword);

public sealed record ChangePasswordRequestDto(
    string CurrentPassword,
    string NewPassword);
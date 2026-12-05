namespace MDMS.Application.DTOs;

public sealed record CreateMeterRequestDto(
    string? MeterId,
    string OwnerId,
    string ZoneId,
    string TariffCategory,
    string Address,
    double InitialReading = 0,
    DateOnly? InstalledDate = null);

public sealed record UpdateMeterRequestDto(
    string OwnerId,
    string ZoneId,
    string TariffCategory,
    string Address,
    string Status,
    int? ExpectedVersion = null);

public sealed record CreateCustomerRequestDto(
    string Name,
    string Email,
    string Phone,
    string Role,
    string? ZoneId,
    string? InitialPassword = null);

public sealed record UpdateCustomerRequestDto(
    string Name,
    string Email,
    string Phone,
    string? ZoneId,
    string Status,
    string? Role = null,
    int? ExpectedVersion = null);

public sealed record EntityCommandResultDto(
    bool Succeeded,
    string? Error,
    string? EntityId);
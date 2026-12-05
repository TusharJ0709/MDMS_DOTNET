namespace MDMS.Application.DTOs;

public sealed record CreateZoneRequestDto(
    string Name,
    string Location,
    string Pincode,
    string? Description,
    string? AdminId,
    double? Latitude = null,
    double? Longitude = null);

public sealed record UpdateZoneRequestDto(
    string Name,
    string Location,
    string Pincode,
    string? Description,
    string Status,
    string? AdminId,
    double? Latitude = null,
    double? Longitude = null,
    int? ExpectedVersion = null);

public sealed record ZoneCommandResultDto(
    bool Succeeded,
    string? Error,
    string? ZoneId);
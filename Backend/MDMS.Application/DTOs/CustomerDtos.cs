namespace MDMS.Application.DTOs;

public sealed record CustomerDto(
    string Id,
    string Name,
    string Email,
    string Phone,
    string Role,
    string? ZoneId,
    string Status,
    DateOnly JoinedAt,
    int MeterCount);

public sealed record CustomerDetailsDto(
    string Id,
    string Name,
    string Email,
    string Phone,
    string Role,
    string? ZoneId,
    string Status,
    DateOnly JoinedAt,
    IReadOnlyList<MeterDto> Meters);
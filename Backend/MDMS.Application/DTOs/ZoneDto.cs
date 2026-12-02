namespace MDMS.Application.DTOs;

public sealed record ZoneDto(
    string Id,
    string Name,
    string Location,
    string Pincode,
    string Description,
    string AdminId,
    string AdminName,
    string Status,
    int MeterCount,
    double? Latitude,
    double? Longitude);
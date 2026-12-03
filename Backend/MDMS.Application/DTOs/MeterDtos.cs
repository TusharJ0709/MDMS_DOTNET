namespace MDMS.Application.DTOs;

public sealed record MeterDto(
    string Id,
    string OwnerId,
    string OwnerName,
    string ZoneId,
    string ZoneName,
    string Status,
    double LastReading,
    DateTime LastReadingAt,
    DateOnly InstalledDate,
    string TariffCategory,
    string Address);

public sealed record DailyReadingDto(
    string Id,
    DateOnly Date,
    double Reading,
    double Difference,
    string Notes);

public sealed record HourlyReadingDto(
    string Id,
    DateTime Timestamp,
    double Reading,
    double Consumption);

public sealed record MeterReadingsResponseDto(
    string MeterId,
    IReadOnlyList<DailyReadingDto> DailyReadings,
    IReadOnlyList<HourlyReadingDto> HourlyReadings);
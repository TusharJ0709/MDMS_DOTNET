namespace MDMS.Application.DTOs;

public sealed record BillDto(
    string Id,
    string UserId,
    string MeterId,
    string Month,
    decimal Amount,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn,
    decimal ConsumptionKwh = 0m,
    decimal TariffPerKwh = 0m);

public sealed record BillDayDto(
    string Id,
    DateOnly Date,
    double Reading,
    double Consumption,
    decimal Cost);

public sealed record BillDetailsDto(
    string Id,
    string UserId,
    string MeterId,
    string Month,
    decimal Amount,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn,
    IReadOnlyList<BillDayDto> DailyBreakdown,
    decimal OpeningReading = 0m,
    decimal ClosingReading = 0m,
    decimal ConsumptionKwh = 0m,
    decimal TariffPerKwh = 0m);

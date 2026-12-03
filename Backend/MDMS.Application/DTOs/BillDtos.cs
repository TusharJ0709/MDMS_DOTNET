namespace MDMS.Application.DTOs;

public sealed record BillDto(
    string Id,
    string UserId,
    string MeterId,
    string Month,
    decimal Amount,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn);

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
    IReadOnlyList<BillDayDto> DailyBreakdown);
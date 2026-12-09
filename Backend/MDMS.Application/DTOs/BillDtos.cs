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
    double OpeningReading = 0,
    double ClosingReading = 0,
    double Consumption = 0,
    decimal TariffRate = 0,
    string BillingPeriod = "",
    string CalculationSummary = "");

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
    double OpeningReading = 0,
    double ClosingReading = 0,
    double Consumption = 0,
    decimal TariffRate = 0,
    string BillingPeriod = "",
    IReadOnlyList<PaymentTransactionDto>? Payments = null,
    string CalculationSummary = "");
namespace MDMS.Application.DTOs;

public sealed record ChartPointDto(
    string Period,
    double Value,
    double Previous,
    string? ZoneName);

public sealed record EndUserDashboardDto(
    string CustomerId,
    string CustomerName,
    string ZoneName,
    string PrimaryMeterId,
    DateTime LastSyncedAt,
    double CurrentConsumptionKwh,
    decimal CurrentMonthBillAmount,
    DateOnly? CurrentMonthDueDate,
    decimal OutstandingBalance,
    decimal LastPaymentAmount,
    DateOnly? LastPaidOn,
    IReadOnlyList<ChartPointDto> DaySeries,
    IReadOnlyList<ChartPointDto> WeekSeries,
    IReadOnlyList<ChartPointDto> MonthSeries,
    IReadOnlyList<ChartPointDto> YearSeries);

public sealed record ZoneDashboardDto(
    string ZoneId,
    string ZoneName,
    int ActiveMeters,
    int TotalMeters,
    double CurrentMonthAverageUsage,
    double OverallAverageUsage,
    int PendingAlertsCount,
    IReadOnlyList<ChartPointDto> WeekSeries,
    IReadOnlyList<ChartPointDto> MonthSeries);

public sealed record EnterpriseDashboardDto(
    int TotalZones,
    int TotalMeters,
    int CriticalAlertsCount,
    IReadOnlyList<ChartPointDto> AverageConsumptionPerZone,
    IReadOnlyList<AlertDto> RecentCriticalAlerts);
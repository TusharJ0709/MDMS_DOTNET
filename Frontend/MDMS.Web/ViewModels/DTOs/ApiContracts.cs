namespace MDMS.Web.DTOs;

public sealed record CustomerDto(
    string Id, string Name, string Email, string Phone, string Role,
    string? ZoneId, string Status, DateOnly JoinedAt, int MeterCount);

public sealed record MeterDto(
    string Id, string OwnerId, string OwnerName, string ZoneId, string ZoneName,
    string Status, double LastReading, DateTime LastReadingAt, DateOnly InstalledDate,
    string TariffCategory, string Address);

public sealed record CustomerDetailsDto(
    string Id, string Name, string Email, string Phone, string Role,
    string? ZoneId, string Status, DateOnly JoinedAt, IReadOnlyList<MeterDto> Meters);

public sealed record DailyReadingDto(string Id, DateOnly Date, double Reading, double Difference, string Notes);
public sealed record HourlyReadingDto(string Id, DateTime Timestamp, double Reading, double Consumption);
public sealed record MeterReadingsResponseDto(
    string MeterId, IReadOnlyList<DailyReadingDto> DailyReadings, IReadOnlyList<HourlyReadingDto> HourlyReadings);

public sealed record BillDto(
    string Id, string UserId, string MeterId, string Month, decimal Amount,
    DateOnly DueDate, string Status, DateOnly? PaidOn, decimal ConsumptionKwh = 0m, decimal TariffPerKwh = 0m);

public sealed record BillDayDto(string Id, DateOnly Date, double Reading, double Consumption, decimal Cost);
public sealed record BillDetailsDto(
    string Id, string UserId, string MeterId, string Month, decimal Amount,
    DateOnly DueDate, string Status, DateOnly? PaidOn, IReadOnlyList<BillDayDto> DailyBreakdown,
    decimal OpeningReading = 0m, decimal ClosingReading = 0m, decimal ConsumptionKwh = 0m, decimal TariffPerKwh = 0m);

public sealed record AlertDto(
    string Id, string ZoneId, string ZoneName, string MeterId,
    string Title, string Severity, string Status, DateTime CreatedAt,
    decimal? ConsumptionKwh = null, decimal? ThresholdKwh = null, string? BillingMonth = null);

public sealed record PaymentTransactionDto(
    string Id, string BillId, string ReferenceNumber, decimal Amount, string Method, string Status, DateTime CreatedAt);
public sealed record MockPaymentResultDto(bool Succeeded, string? Error, PaymentTransactionDto? Transaction, string BillStatus);
public sealed record BillingWorkflowResultDto(bool Succeeded, string? Error, BillDetailsDto? Bill, bool HighConsumptionAlertCreated = false);
public sealed record HighConsumptionAlertDto(
    string Id, string MeterId, string ZoneId, string ZoneName, string BillingMonth,
    decimal ConsumptionKwh, decimal ThresholdKwh, string Status, DateTime CreatedAt);
public sealed record MeterCommandResultDto(
    string Id, string MeterId, string CommandType, string Status, int AttemptCount, string? Result,
    DateTime CreatedAt, DateTime UpdatedAt, DateTime? CompletedAt);
public sealed record BulkCommandRequestResultDto(
    string Id, string CommandType, string Status, int CommandCount, int SucceededCount, int FailedCount,
    DateTime CreatedAt, DateTime UpdatedAt, IReadOnlyList<MeterCommandResultDto> Commands);
public sealed record BulkCommandSubmissionResultDto(bool Succeeded, string? Error, BulkCommandRequestResultDto? Request);

public sealed record NotificationDto(
    string Id, string UserId, string Title, string Message, string Type, bool Read, DateTime CreatedAt);

public sealed record AuditLogDto(
    string Id, DateTime Timestamp, string UserId, string UserName, string Action, string Resource, string Status);

public sealed record ZoneSettingsDto(
    string Id, string ZoneId, double HighConsumption, double LowConsumption,
    int AbnormalFrequencyHours, int InactiveMeterDays, bool EmailEnabled, bool SmsEnabled);

public sealed record EnterpriseSettingsDto(
    string Id, int DataRetentionYears, int AutoLogoutMinutes, int AuditRetentionYears,
    string TimeZone, string Language, string Currency, bool EmailEnabled, bool SmsEnabled);

public sealed record UserNotificationPreferenceDto(string Id, string UserId, bool EmailEnabled, bool SmsEnabled);

public sealed record UserProfileDto(
    string Id, string Name, string Email, string Phone, string Role,
    string? ZoneId, string? ZoneName, string Status, DateOnly JoinedAt);

public sealed record ChartPointDto(string Period, double Value, double Previous, string? ZoneName);

public sealed record EndUserDashboardDto(
    string CustomerId, string CustomerName, string ZoneName, string PrimaryMeterId,
    DateTime LastSyncedAt, double CurrentConsumptionKwh, decimal CurrentMonthBillAmount,
    DateOnly? CurrentMonthDueDate, decimal OutstandingBalance, decimal LastPaymentAmount,
    DateOnly? LastPaidOn, IReadOnlyList<ChartPointDto> DaySeries, IReadOnlyList<ChartPointDto> WeekSeries,
    IReadOnlyList<ChartPointDto> MonthSeries, IReadOnlyList<ChartPointDto> YearSeries);

public sealed record ZoneDashboardDto(
    string ZoneId, string ZoneName, int ActiveMeters, int TotalMeters,
    double CurrentMonthAverageUsage, double OverallAverageUsage, int PendingAlertsCount,
    IReadOnlyList<ChartPointDto> WeekSeries, IReadOnlyList<ChartPointDto> MonthSeries);

public sealed record EnterpriseDashboardDto(
    int TotalZones, int TotalMeters, int CriticalAlertsCount,
    IReadOnlyList<ChartPointDto> AverageConsumptionPerZone, IReadOnlyList<AlertDto> RecentCriticalAlerts);

public sealed record PagedResultDto<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
}

public sealed record BulkActionItemResultDto(string Id, bool Succeeded, string? Error);

public sealed record BulkActionResultDto(
    int TotalRequested,
    int SucceededCount,
    int FailedCount,
    IReadOnlyList<BulkActionItemResultDto> Outcomes);

public sealed record CsvPreviewRowDto(
    int RowNumber,
    bool IsValid,
    string? Error,
    IReadOnlyDictionary<string, string> Fields);

public sealed record CsvImportPreviewDto(
    string EntityType,
    int TotalRows,
    int ValidCount,
    int InvalidCount,
    IReadOnlyList<CsvPreviewRowDto> Rows,
    string? ErrorReportCsv);

public sealed record CsvImportCommitResultDto(
    bool Succeeded,
    int ImportedCount,
    int FailedCount,
    string? Error,
    IReadOnlyList<CsvPreviewRowDto> RowErrors,
    string? Warning = null);

public sealed record ZoneMapMarkerDto(
    string Id,
    string Name,
    string Location,
    string Status,
    double Latitude,
    double Longitude,
    int CustomerCount,
    int MeterCount,
    double MonthlyConsumptionKwh,
    int CriticalAlertCount);

public sealed record ConsumptionReportPointDto(
    string Label,
    double Value,
    double PreviousValue);

public sealed record ConsumptionReportDto(
    string Title,
    string Scope,
    string Period,
    string? ZoneName,
    string? MeterId,
    DateOnly FromDate,
    DateOnly ToDate,
    DateTime GeneratedAtUtc,
    double TotalConsumptionKwh,
    double AverageConsumptionKwh,
    IReadOnlyList<ConsumptionReportPointDto> Series);

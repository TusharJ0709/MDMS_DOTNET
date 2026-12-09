namespace MDMS.Application.DTOs;

public sealed record PagedResultDto<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount)
{
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling(TotalCount / (double)PageSize) : 1;
}

public sealed record BulkDeactivateRequestDto(IReadOnlyList<string> Ids);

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

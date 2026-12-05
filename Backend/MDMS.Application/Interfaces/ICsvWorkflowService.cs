using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface ICsvWorkflowService
{
    Task<CsvImportPreviewDto> PreviewCustomersCsvAsync(Stream csvStream, string? targetZoneId = null, CancellationToken ct = default);
    Task<CsvImportCommitResultDto> CommitCustomersCsvAsync(Stream csvStream, string? targetZoneId = null, bool importValidOnly = false, CancellationToken ct = default);

    Task<CsvImportPreviewDto> PreviewMetersCsvAsync(Stream csvStream, string? targetZoneId = null, CancellationToken ct = default);
    Task<CsvImportCommitResultDto> CommitMetersCsvAsync(Stream csvStream, string? targetZoneId = null, bool importValidOnly = false, CancellationToken ct = default);

    Task<byte[]> ExportMetersCsvAsync(string? zoneId = null, string? ownerId = null, string? status = null, string? search = null, CancellationToken ct = default);
    Task<byte[]> ExportCustomersCsvAsync(string? zoneId = null, string? role = null, string? status = null, string? search = null, CancellationToken ct = default);
    Task<byte[]> ExportAuditLogsCsvAsync(string? user = null, string? action = null, string? resource = null, string? status = null, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default);

    Task<BulkActionResultDto> BulkDeactivateMetersAsync(IReadOnlyList<string> meterIds, CancellationToken ct = default);
    Task<BulkActionResultDto> BulkDeactivateCustomersAsync(IReadOnlyList<string> userIds, CancellationToken ct = default);
}

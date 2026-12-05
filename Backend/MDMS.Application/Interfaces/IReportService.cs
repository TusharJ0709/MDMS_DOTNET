using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IReportService
{
    Task<(ConsumptionReportDto? Report, bool Forbidden)> GetConsumptionReportAsync(
        string scope,
        string period,
        string? zoneId,
        string? meterId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    Task<(byte[]? Bytes, string FileName, bool Forbidden)> ExportConsumptionReportCsvAsync(
        string scope,
        string period,
        string? zoneId,
        string? meterId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    Task<(byte[]? Bytes, string FileName, bool Forbidden)> ExportConsumptionReportPdfAsync(
        string scope,
        string period,
        string? zoneId,
        string? meterId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken ct = default);

    Task<byte[]> ExportAuditLogsPdfAsync(
        string? user = null,
        string? action = null,
        string? resource = null,
        string? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken ct = default);

    Task<(byte[]? Bytes, string FileName, bool NotFound, bool Forbidden)> GenerateBillPdfAsync(
        string billId,
        CancellationToken ct = default);
}

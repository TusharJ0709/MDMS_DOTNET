using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IMeterReadService
{
    Task<IReadOnlyList<MeterDto>> GetMetersAsync(
        string? zoneId = null,
        string? ownerId = null,
        string? status = null,
        string? search = null,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<MeterDto>> GetMetersPagedAsync(
        string? zoneId = null,
        string? ownerId = null,
        string? status = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default);

    Task<MeterDto?> GetMeterByIdAsync(
        string id,
        CancellationToken cancellationToken = default);

    Task<MeterReadingsResponseDto?> GetMeterReadingsAsync(
        string meterId,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<DailyReadingDto>?> GetMeterDailyReadingsPagedAsync(
        string meterId,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default);
}

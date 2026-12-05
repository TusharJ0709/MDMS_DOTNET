using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IZoneReadService
{
    Task<IReadOnlyList<ZoneDto>> GetAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ZoneDto>> GetZonesAsync(CancellationToken ct = default);
    Task<ZoneDto?> GetZoneByIdAsync(string zoneId, CancellationToken ct = default);

    Task<PagedResultDto<ZoneDto>> GetZonesPagedAsync(
        string? search = null,
        string? status = null,
        string? scopedZoneId = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken ct = default);

    Task<IReadOnlyList<ZoneMapMarkerDto>> GetZoneMapSummariesAsync(
        string? scopedZoneId = null,
        CancellationToken ct = default);
}

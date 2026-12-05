using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IBillReadService
{
    Task<IReadOnlyList<BillDto>> GetBillsAsync(
        string? userId = null,
        string? meterId = null,
        string? status = null,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<BillDto>> GetBillsPagedAsync(
        string? userId = null,
        string? zoneId = null,
        string? meterId = null,
        string? status = null,
        string? month = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default);

    Task<BillDetailsDto?> GetBillByIdAsync(
        string id,
        CancellationToken cancellationToken = default);
}

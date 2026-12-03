using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IBillReadService
{
    Task<IReadOnlyList<BillDto>> GetBillsAsync(
        string? userId = null,
        string? meterId = null,
        string? status = null,
        CancellationToken cancellationToken = default);

    Task<BillDetailsDto?> GetBillByIdAsync(
        string id,
        CancellationToken cancellationToken = default);
}
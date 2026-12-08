using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IBulkCommandService
{
    Task<BulkCommandSubmitResultDto> SubmitBulkCommandAsync(BulkCommandSubmitRequestDto request, CancellationToken ct = default);
    Task<IReadOnlyList<BulkCommandRequestDto>> GetBulkRequestsAsync(CancellationToken ct = default);
    Task<(bool NotFound, bool Forbidden, BulkCommandRequestDto? Request)> GetBulkRequestByIdAsync(string requestId, CancellationToken ct = default);
    Task<(bool NotFound, bool Forbidden, IReadOnlyList<MeterCommandDto> Items)> GetCommandsForRequestAsync(string requestId, CancellationToken ct = default);
}

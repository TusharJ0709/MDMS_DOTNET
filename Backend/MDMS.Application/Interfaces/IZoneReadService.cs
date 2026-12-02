using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IZoneReadService
{
    Task<IReadOnlyList<ZoneDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<ZoneDto?> GetByIdAsync(string id, CancellationToken cancellationToken = default);
}
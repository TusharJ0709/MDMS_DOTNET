using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IMeterCommandService
{
    Task<EntityCommandResultDto> CreateMeterAsync(CreateMeterRequestDto request, CancellationToken ct = default);
    Task<EntityCommandResultDto> UpdateMeterAsync(string meterId, UpdateMeterRequestDto request, CancellationToken ct = default);
    Task<EntityCommandResultDto> ToggleMeterStatusAsync(string meterId, CancellationToken ct = default);
}
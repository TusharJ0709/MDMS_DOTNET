using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IZoneCommandService
{
    Task<ZoneCommandResultDto> CreateZoneAsync(CreateZoneRequestDto request, CancellationToken ct = default);
    Task<ZoneCommandResultDto> UpdateZoneAsync(string zoneId, UpdateZoneRequestDto request, CancellationToken ct = default);
    Task<ZoneCommandResultDto> ToggleZoneStatusAsync(string zoneId, CancellationToken ct = default);
}
using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IDashboardReadService
{
    Task<EndUserDashboardDto?> GetEndUserDashboardAsync(
        string? userId = null,
        CancellationToken cancellationToken = default);

    Task<ZoneDashboardDto?> GetZoneDashboardAsync(
        string? zoneId = null,
        CancellationToken cancellationToken = default);

    Task<EnterpriseDashboardDto> GetEnterpriseDashboardAsync(
        CancellationToken cancellationToken = default);
}
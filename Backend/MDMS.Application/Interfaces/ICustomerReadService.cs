using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface ICustomerReadService
{
    Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(
        string? zoneId = null,
        string? role = null,
        string? status = null,
        string? search = null,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<CustomerDto>> GetCustomersPagedAsync(
        string? zoneId = null,
        string? role = null,
        string? status = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default);

    Task<CustomerDetailsDto?> GetCustomerByIdAsync(
        string id,
        CancellationToken cancellationToken = default);
}

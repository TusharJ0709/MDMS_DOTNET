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

    Task<CustomerDetailsDto?> GetCustomerByIdAsync(
        string id,
        CancellationToken cancellationToken = default);
}
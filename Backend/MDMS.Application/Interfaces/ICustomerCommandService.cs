using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface ICustomerCommandService
{
    Task<EntityCommandResultDto> CreateCustomerAsync(CreateCustomerRequestDto request, CancellationToken ct = default);
    Task<EntityCommandResultDto> UpdateCustomerAsync(string userId, UpdateCustomerRequestDto request, CancellationToken ct = default);
    Task<EntityCommandResultDto> ToggleCustomerStatusAsync(string userId, CancellationToken ct = default);
}
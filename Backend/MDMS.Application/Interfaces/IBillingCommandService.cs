using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IBillingCommandService
{
    Task<GenerateBillResultDto> GenerateBillAsync(GenerateBillRequestDto request, CancellationToken ct = default);
}

using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IMockPaymentService
{
    Task<MockPaymentResultDto> ProcessMockPaymentAsync(string billId, MockPaymentRequestDto request, CancellationToken ct = default);
    Task<(bool NotFound, bool Forbidden, IReadOnlyList<PaymentTransactionDto> Items)> GetBillPaymentsAsync(string billId, CancellationToken ct = default);
}

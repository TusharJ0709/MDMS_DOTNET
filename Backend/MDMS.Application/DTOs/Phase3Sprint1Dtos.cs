namespace MDMS.Application.DTOs;

public sealed record PaymentTransactionDto(
    string Id,
    string BillId,
    string UserId,
    string MeterId,
    string ReferenceNumber,
    decimal Amount,
    string MethodLabel,
    string Status,
    string? FailureReason,
    DateTime CreatedAt);

public sealed record GenerateBillRequestDto(
    string MeterId,
    string BillingPeriod,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null);

public sealed record GenerateBillResultDto(
    bool Succeeded,
    bool IsConflict,
    bool IsForbidden,
    bool IsNotFound,
    string? Error,
    BillDto? Bill,
    AlertDto? GeneratedAlert = null);

public sealed record MockPaymentRequestDto(
    string MethodLabel,
    bool SimulateFailure = false);

public sealed record MockPaymentResultDto(
    bool Succeeded,
    bool IsConflict,
    bool IsForbidden,
    bool IsNotFound,
    string? Error,
    PaymentTransactionDto? Transaction,
    string? UpdatedBillStatus = null,
    DateOnly? PaidOn = null);

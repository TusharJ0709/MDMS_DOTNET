namespace MDMS.Application.DTOs;

public sealed record GenerateBillRequestDto(string MeterId, string Month);

public sealed record BillingWorkflowResultDto(
    bool Succeeded,
    string? Error,
    BillDetailsDto? Bill,
    bool HighConsumptionAlertCreated = false);

public sealed record MockPaymentRequestDto(string Method);

public sealed record PaymentTransactionDto(
    string Id,
    string BillId,
    string ReferenceNumber,
    decimal Amount,
    string Method,
    string Status,
    DateTime CreatedAt);

public sealed record MockPaymentResultDto(
    bool Succeeded,
    string? Error,
    PaymentTransactionDto? Transaction,
    string BillStatus);

public sealed record HighConsumptionAlertDto(
    string Id,
    string MeterId,
    string ZoneId,
    string ZoneName,
    string BillingMonth,
    decimal ConsumptionKwh,
    decimal ThresholdKwh,
    string Status,
    DateTime CreatedAt);

public sealed record HighConsumptionEvaluationDto(
    bool AlertCreated,
    string MeterId,
    string Month,
    decimal ConsumptionKwh,
    decimal ThresholdKwh,
    string? AlertId);

public sealed record BulkMeterCommandRequestDto(
    IReadOnlyList<string> MeterIds,
    string CommandType);

public sealed record MeterCommandMessageDto(string CommandId, int RetryCount = 0);

public sealed record MeterCommandResultDto(
    string Id,
    string MeterId,
    string CommandType,
    string Status,
    int AttemptCount,
    string? Result,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? CompletedAt);

public sealed record BulkCommandRequestResultDto(
    string Id,
    string CommandType,
    string Status,
    int CommandCount,
    int SucceededCount,
    int FailedCount,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<MeterCommandResultDto> Commands);

public sealed record BulkCommandSubmissionResultDto(
    bool Succeeded,
    string? Error,
    BulkCommandRequestResultDto? Request);

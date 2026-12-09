using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IBillingWorkflowService
{
    Task<BillingWorkflowResultDto> GenerateBillAsync(string meterId, string month, CancellationToken cancellationToken = default);
}

public interface IPaymentWorkflowService
{
    Task<MockPaymentResultDto> PayAsync(string billId, string userId, string method, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PaymentTransactionDto>> GetTransactionsAsync(string billId, CancellationToken cancellationToken = default);
}

public interface IHighConsumptionAlertService
{
    Task<HighConsumptionEvaluationDto?> EvaluateAsync(string meterId, string month, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HighConsumptionAlertDto>> GetAlertsAsync(string? userId, string? zoneId, CancellationToken cancellationToken = default);
}

public interface IMockPaymentGateway
{
    Task<bool> AttemptAsync(string method, decimal amount, CancellationToken cancellationToken = default);
}

public interface IMeterCommandPublisher
{
    Task PublishAsync(string commandId, int retryCount = 0, CancellationToken cancellationToken = default);
}

public interface IBulkMeterCommandService
{
    Task<BulkCommandSubmissionResultDto> SubmitAsync(
        IReadOnlyList<string> meterIds,
        string commandType,
        string requestedBy,
        string? zoneId,
        CancellationToken cancellationToken = default);

    Task<BulkCommandRequestResultDto?> GetRequestAsync(string requestId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MeterCommandResultDto>?> GetCommandsAsync(string requestId, CancellationToken cancellationToken = default);
    Task<(bool Succeeded, string? Error)> RetryPendingAsync(string requestId, string? zoneId, CancellationToken cancellationToken = default);
}

public interface IMeterCommandProcessor
{
    Task ProcessAsync(string commandId, CancellationToken cancellationToken = default);
    Task FailAsync(string commandId, string error, CancellationToken cancellationToken = default);
}

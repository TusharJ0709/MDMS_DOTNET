namespace MDMS.Application.DTOs;

public sealed record BulkCommandSubmitRequestDto(
    string CommandType,
    IReadOnlyList<string> MeterIds);

public sealed record MeterCommandQueueMessage(
    string CommandId,
    string BulkRequestId,
    string MeterId,
    string CommandType);

public sealed record BulkCommandRequestDto(
    string Id,
    string CommandType,
    string RequestedByUserId,
    string RequestedByEmail,
    string? ZoneId,
    int TotalCount,
    int SucceededCount,
    int FailedCount,
    string Status,
    DateTime CreatedAt,
    DateTime? CompletedAt);

public sealed record MeterCommandDto(
    string Id,
    string BulkCommandRequestId,
    string MeterId,
    string ZoneId,
    string CommandType,
    string Status,
    int AttemptCount,
    string? ResultPayload,
    string? ErrorMessage,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record BulkCommandSubmitResultDto(
    bool Succeeded,
    bool IsForbidden,
    string? Error,
    BulkCommandRequestDto? Request,
    IReadOnlyList<MeterCommandDto>? Commands = null);

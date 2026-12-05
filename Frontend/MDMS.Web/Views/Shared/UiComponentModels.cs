namespace MDMS.Web.Views.Shared;

public sealed record StatCardViewModel(
    string Label,
    string Value,
    string? Hint = null,
    string? LinkUrl = null,
    string? LinkText = null);

public sealed record PageHeaderViewModel(
    string Title,
    string? Subtitle = null,
    string? ActionUrl = null,
    string? ActionText = null);

public sealed record EmptyStateViewModel(
    string Title,
    string Message);

public sealed record ErrorStateViewModel(
    string Message,
    string? RetryUrl = null);

public sealed record PaginationViewModel(
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
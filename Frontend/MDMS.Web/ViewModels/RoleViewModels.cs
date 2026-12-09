using MDMS.Web.DTOs;

namespace MDMS.Web.ViewModels;

// --- End-User ViewModels ---
public sealed class EndUserDashboardViewModel
{
    public EndUserDashboardDto? Data { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class EndUserBillsViewModel
{
    public IReadOnlyList<BillDto> Bills { get; init; } = [];
    public IReadOnlyList<MeterDto> AvailableMeters { get; init; } = [];
    public string? SelectedStatus { get; init; }
    public string? Month { get; init; }
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public string? ErrorMessage { get; init; }
}

public sealed class EndUserBillDetailsViewModel
{
    public BillDetailsDto? Bill { get; init; }
    public IReadOnlyList<PaymentTransactionDto> Payments { get; init; } = [];
    public string? ErrorMessage { get; init; }
}

public sealed class EndUserConsumptionAlertsViewModel
{
    public IReadOnlyList<HighConsumptionAlertDto> Alerts { get; init; } = [];
    public string? ErrorMessage { get; init; }
}

public sealed class EndUserMeterCommandListViewModel
{
    public IReadOnlyList<MeterDto> Meters { get; init; } = [];
    public string? ErrorMessage { get; init; }
}

public sealed class MeterCommandRequestViewModel
{
    public BulkCommandRequestResultDto? Request { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class EndUserMeterDataViewModel
{
    public string MeterId { get; init; } = string.Empty;
    public IReadOnlyList<MeterDto> AvailableMeters { get; init; } = [];
    public MeterReadingsResponseDto? Readings { get; init; }
    public IReadOnlyList<DailyReadingDto> DailyReadings { get; init; } = [];
    public ConsumptionReportDto? Report { get; init; }
    public string SelectedRange { get; init; } = "month";
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public string? ErrorMessage { get; init; }
}

public sealed class EndUserAlertsViewModel
{
    public IReadOnlyList<NotificationDto> Notifications { get; init; } = [];
    public bool UnreadOnly { get; init; }
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public bool HasUnread { get; init; }
    public string? ErrorMessage { get; init; }
}

// --- Zone Admin ViewModels ---
public sealed class ZoneDashboardViewModel
{
    public ZoneDashboardDto? Data { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class ZoneMetersViewModel
{
    public string ZoneId { get; init; } = string.Empty;
    public string ZoneName { get; init; } = string.Empty;
    public IReadOnlyList<MeterDto> Meters { get; init; } = [];
    public IReadOnlyList<CustomerDto> ZoneCustomers { get; init; } = [];
    public string? SelectedStatus { get; init; }
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public CsvImportPreviewDto? ImportPreview { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class MeterDetailsViewModel
{
    public MeterDto? Meter { get; init; }
    public MeterReadingsResponseDto? Readings { get; init; }
    public string BackController { get; init; } = "Zone";
    public string? ErrorMessage { get; init; }
}

public sealed class ZoneUsersViewModel
{
    public string ZoneId { get; init; } = string.Empty;
    public string ZoneName { get; init; } = string.Empty;
    public IReadOnlyList<CustomerDto> Customers { get; init; } = [];
    public CustomerDetailsDto? SelectedCustomer { get; init; }
    public string? SelectedStatus { get; init; }
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public CsvImportPreviewDto? ImportPreview { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class ZoneReportsViewModel
{
    public string ZoneId { get; init; } = string.Empty;
    public string ZoneName { get; init; } = string.Empty;
    public IReadOnlyList<MeterDto> Meters { get; init; } = [];
    public string? SelectedMeterId { get; init; }
    public string SelectedPeriod { get; init; } = "month";
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public MeterReadingsResponseDto? Readings { get; init; }
    public ConsumptionReportDto? Report { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class ZoneAlertsViewModel
{
    public string ZoneName { get; init; } = string.Empty;
    public IReadOnlyList<AlertDto> Alerts { get; init; } = [];
    public string? SelectedSeverity { get; init; }
    public string? SelectedStatus { get; init; }
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public string? ErrorMessage { get; init; }
}

public sealed class ZoneSettingsViewModel
{
    public string ZoneName { get; init; } = string.Empty;
    public ZoneSettingsDto? Settings { get; set; }
    public string? StatusMessage { get; set; }
    public string? ErrorMessage { get; init; }
}

// --- Enterprise Admin ViewModels ---
public sealed class EnterpriseDashboardViewModel
{
    public EnterpriseDashboardDto? Data { get; init; }
    public IReadOnlyList<ZoneMapMarkerDto> MapMarkers { get; init; } = [];
    public string? GoogleMapsApiKey { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class EnterpriseZoneDetailsViewModel
{
    public ZoneDto? Zone { get; init; }
    public IReadOnlyList<MeterDto> Meters { get; init; } = [];
    public IReadOnlyList<CustomerDto> Users { get; init; } = [];
    public string? ErrorMessage { get; init; }
}

public sealed class EnterpriseMetersViewModel
{
    public IReadOnlyList<MeterDto> Meters { get; init; } = [];
    public IReadOnlyList<ZoneDto> Zones { get; init; } = [];
    public string? SelectedZoneId { get; init; }
    public string? SelectedStatus { get; init; }
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public string? ErrorMessage { get; init; }
}

public sealed class EnterpriseUsersViewModel
{
    public IReadOnlyList<CustomerDto> Admins { get; init; } = [];
    public IReadOnlyList<CustomerDto> Consumers { get; init; } = [];
    public IReadOnlyList<CustomerDto> PagedUsers { get; init; } = [];
    public IReadOnlyList<ZoneDto> Zones { get; init; } = [];
    public string? SelectedRole { get; init; }
    public string? SelectedStatus { get; init; }
    public string? SelectedZoneId { get; init; }
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public int ActiveCount { get; init; }
    public int InactiveCount { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class EnterpriseReportsViewModel
{
    public IReadOnlyList<ChartPointDto> ZoneComparison { get; init; } = [];
    public IReadOnlyList<ZoneDto> Zones { get; init; } = [];
    public ConsumptionReportDto? Report { get; init; }
    public string? SelectedZoneId { get; init; }
    public string SelectedPeriod { get; init; } = "month";
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public string? ErrorMessage { get; init; }
}

public sealed class EnterpriseAlertsViewModel
{
    public IReadOnlyList<AlertDto> Alerts { get; init; } = [];
    public IReadOnlyList<ZoneDto> Zones { get; init; } = [];
    public string? SelectedZoneId { get; init; }
    public string? SelectedSeverity { get; init; }
    public string? SelectedStatus { get; init; }
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public string? ErrorMessage { get; init; }
}

public sealed class EnterpriseAuditLogsViewModel
{
    public IReadOnlyList<AuditLogDto> Logs { get; init; } = [];
    public string? UserFilter { get; init; }
    public string? ActionFilter { get; init; }
    public string? ResourceFilter { get; init; }
    public string? StatusFilter { get; init; }
    public DateOnly? FromFilter { get; init; }
    public DateOnly? ToFilter { get; init; }
    public DateOnly? DateFilter { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 15;
    public int TotalCount { get; init; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public string? ErrorMessage { get; init; }
}

public sealed class EnterpriseSettingsViewModel
{
    public EnterpriseSettingsDto? Settings { get; set; }
    public string? StatusMessage { get; set; }
    public string? ErrorMessage { get; init; }
}

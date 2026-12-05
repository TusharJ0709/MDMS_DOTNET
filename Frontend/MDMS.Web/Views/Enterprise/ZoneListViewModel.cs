using MDMS.Web.DTOs;

namespace MDMS.Web.ViewModels.Enterprise;

public sealed class ZoneListViewModel
{
    public IReadOnlyList<ZoneDto> Zones { get; set; } = [];
    public IReadOnlyList<CustomerDto> AvailableAdmins { get; set; } = [];
    public string? Search { get; set; }
    public string? SelectedStatus { get; set; }
    public string? SortBy { get; set; }
    public string? SortDir { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize)) : 1;
    public string? ErrorMessage { get; set; }
}

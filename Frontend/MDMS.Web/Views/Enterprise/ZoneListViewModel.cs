using MDMS.Web.DTOs;

namespace MDMS.Web.ViewModels.Enterprise;

public sealed class ZoneListViewModel
{
    public IReadOnlyList<ZoneDto> Zones { get; init; } = [];
    public string? ErrorMessage { get; init; }
}
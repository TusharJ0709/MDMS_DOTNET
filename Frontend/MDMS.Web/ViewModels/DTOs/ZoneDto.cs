namespace MDMS.Web.DTOs;

public sealed class ZoneDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Pincode { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string AdminName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string AdminId { get; set; } = string.Empty;
    public int MeterCount { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
}

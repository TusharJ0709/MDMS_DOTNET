using Microsoft.AspNetCore.Identity;

namespace MDMS.Infrastructure.Identity;

public sealed class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = "EndUser"; // EnterpriseAdmin | ZoneAdmin | EndUser
    public string? ZoneId { get; set; }
    public string Status { get; set; } = "Active"; // Active | Inactive
    public DateOnly JoinedAt { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public string? DomainUserId { get; set; } // Links to existing seeded Users table ID (e.g., "usr-1")
}
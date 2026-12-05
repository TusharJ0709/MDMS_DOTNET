namespace MDMS.Application.Interfaces;

public interface ICurrentUserContext
{
    string? IdentityUserId { get; }
    string? DomainUserId { get; }
    string? Email { get; }
    string? Role { get; }
    string? ZoneId { get; }
    bool IsAuthenticated { get; }
    bool IsEnterpriseAdmin => string.Equals(Role, "EnterpriseAdmin", StringComparison.OrdinalIgnoreCase);
    bool IsZoneAdmin => string.Equals(Role, "ZoneAdmin", StringComparison.OrdinalIgnoreCase);
    bool IsEndUser => string.Equals(Role, "EndUser", StringComparison.OrdinalIgnoreCase);
}
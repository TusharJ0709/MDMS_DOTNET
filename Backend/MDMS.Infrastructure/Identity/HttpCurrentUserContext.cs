using System.Security.Claims;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Http;

namespace MDMS.Infrastructure.Identity;

public sealed class HttpCurrentUserContext(IHttpContextAccessor httpContextAccessor) : ICurrentUserContext
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated ?? false;
    public string? IdentityUserId => User?.FindFirstValue("identity_id") ?? User?.FindFirstValue(ClaimTypes.NameIdentifier);
    public string? DomainUserId => User?.FindFirstValue("domain_user_id") ?? User?.FindFirstValue(ClaimTypes.NameIdentifier);
    public string? Email => User?.FindFirstValue(ClaimTypes.Email);
    public string? Role => User?.FindFirstValue(ClaimTypes.Role);
    public string? ZoneId => User?.FindFirstValue("zone_id");
}
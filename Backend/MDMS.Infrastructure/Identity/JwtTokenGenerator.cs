using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace MDMS.Infrastructure.Identity;

public sealed class JwtTokenGenerator(IConfiguration config)
{
    public (string Token, DateTime ExpiresAtUtc) Generate(ApplicationUser user)
    {
        var key = config["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key is not configured.");
        var issuer = config["Jwt:Issuer"] ?? "MDMS.API";
        var audience = config["Jwt:Audience"] ?? "MDMS.Web";
        var expiryMinutes = int.TryParse(config["Jwt:AccessTokenMinutes"], out var accessMins) && accessMins > 0
            ? accessMins
            : (int.TryParse(config["Jwt:ExpiryMinutes"], out var mins) && mins > 0 ? mins : 15);

        var expires = DateTime.UtcNow.AddMinutes(expiryMinutes);
        var domainId = user.DomainUserId ?? user.Id;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, domainId),
            new("identity_id", user.Id),
            new("domain_user_id", domainId),
            new(ClaimTypes.Role, user.Role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (!string.IsNullOrWhiteSpace(user.ZoneId))
            claims.Add(new("zone_id", user.ZoneId));

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: expires,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
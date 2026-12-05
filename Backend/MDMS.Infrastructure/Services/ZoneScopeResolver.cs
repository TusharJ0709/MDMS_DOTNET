using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class ZoneScopeResolver(ApplicationDbContext db, ICurrentUserContext currentUser) : IZoneScopeResolver
{
    public async Task<string?> ResolveZoneAdminZoneIdAsync(CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(currentUser.ZoneId))
            return currentUser.ZoneId.Trim();

        if (!string.IsNullOrWhiteSpace(currentUser.DomainUserId))
        {
            var fromUser = await db.AppUsers
                .AsNoTracking()
                .Where(u => u.Id == currentUser.DomainUserId)
                .Select(u => u.ZoneId)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(fromUser))
                return fromUser.Trim();

            var fromZone = await db.Zones
                .AsNoTracking()
                .Where(z => z.AdminId == currentUser.DomainUserId)
                .Select(z => z.Id)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(fromZone))
                return fromZone.Trim();
        }

        if (!string.IsNullOrWhiteSpace(currentUser.Email))
        {
            var email = currentUser.Email.Trim().ToLowerInvariant();
            var fromEmail = await db.AppUsers
                .AsNoTracking()
                .Where(u => u.Email.ToLower() == email)
                .Select(u => u.ZoneId)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(fromEmail))
                return fromEmail.Trim();
        }

        return null;
    }
}
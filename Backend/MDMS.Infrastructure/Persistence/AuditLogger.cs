using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Persistence;

public sealed class AuditLogger(
    ApplicationDbContext db,
    ICurrentUserContext currentUser) : IAuditLogger
{
    public async Task LogAsync(
        string action,
        string resource,
        string status = "Success",
        CancellationToken ct = default)
    {
        var actorId = currentUser.DomainUserId ?? currentUser.IdentityUserId ?? "system";
        var actorName = currentUser.Email;

        if (string.IsNullOrWhiteSpace(actorName) && currentUser.IsAuthenticated)
        {
            actorName = await db.AppUsers
                .AsNoTracking()
                .Where(u => u.Id == actorId)
                .Select(u => u.Email)
                .FirstOrDefaultAsync(ct);

            if (string.IsNullOrWhiteSpace(actorName) && !string.IsNullOrWhiteSpace(currentUser.IdentityUserId))
            {
                actorName = await db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == currentUser.IdentityUserId)
                    .Select(u => u.Email)
                    .FirstOrDefaultAsync(ct);
            }
        }

        db.AuditLogs.Add(new AuditLog
        {
            Id = $"audit-{Guid.NewGuid():N}",
            Timestamp = DateTime.UtcNow,
            UserId = actorId,
            UserName = actorName ?? "system@mdms.local",
            Action = action,
            Resource = resource,
            Status = status
        });

        await db.SaveChangesAsync(ct);
    }
}
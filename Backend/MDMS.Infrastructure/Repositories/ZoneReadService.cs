using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class ZoneReadService(ApplicationDbContext db) : IZoneReadService
{
    public async Task<IReadOnlyList<ZoneDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await db.Zones
            .AsNoTracking()
            .OrderBy(z => z.Name)
            .Select(z => new ZoneDto(
                z.Id,
                z.Name,
                z.Location,
                z.Pincode,
                z.Description,
                z.AdminId,
                z.AdminName,
                z.Status,
                z.MeterCount,
                z.Latitude,
                z.Longitude))
            .ToListAsync(cancellationToken);
    }

    public async Task<ZoneDto?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        return await db.Zones
            .AsNoTracking()
            .Where(z => z.Id == id)
            .Select(z => new ZoneDto(
                z.Id,
                z.Name,
                z.Location,
                z.Pincode,
                z.Description,
                z.AdminId,
                z.AdminName,
                z.Status,
                z.MeterCount,
                z.Latitude,
                z.Longitude))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
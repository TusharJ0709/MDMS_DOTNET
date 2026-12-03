using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class CustomerReadService(ApplicationDbContext db) : ICustomerReadService
{
    public async Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(
        string? zoneId = null,
        string? role = null,
        string? status = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(zoneId))
            query = query.Where(u => u.ZoneId == zoneId.Trim());

        if (!string.IsNullOrWhiteSpace(role))
            query = query.Where(u => u.Role == role.Trim());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(u => u.Status == status.Trim());

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(u =>
                u.Name.ToLower().Contains(term) ||
                u.Email.ToLower().Contains(term) ||
                u.Id.ToLower().Contains(term));
        }

        return await query
            .OrderBy(u => u.Name)
            .Select(u => new CustomerDto(
                u.Id,
                u.Name,
                u.Email,
                u.Phone,
                u.Role,
                u.ZoneId,
                u.Status,
                u.JoinedAt,
                u.MeterCount ?? db.Meters.Count(m => m.OwnerId == u.Id)))
            .ToListAsync(cancellationToken);
    }

    public async Task<CustomerDetailsDto?> GetCustomerByIdAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

        if (user is null)
            return null;

        var meters = await db.Meters
            .AsNoTracking()
            .Where(m => m.OwnerId == user.Id)
            .OrderBy(m => m.Id)
            .Select(m => new MeterDto(
                m.Id,
                m.OwnerId,
                m.OwnerName,
                m.ZoneId,
                m.ZoneName,
                m.Status,
                m.LastReading,
                m.LastReadingAt,
                m.InstalledDate,
                m.TariffCategory,
                m.Address))
            .ToListAsync(cancellationToken);

        return new CustomerDetailsDto(
            user.Id,
            user.Name,
            user.Email,
            user.Phone,
            user.Role,
            user.ZoneId,
            user.Status,
            user.JoinedAt,
            meters);
    }
}
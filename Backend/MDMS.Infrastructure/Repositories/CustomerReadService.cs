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
        var query = BuildFilterQuery(zoneId, role, status, search);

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

    public async Task<PagedResultDto<CustomerDto>> GetCustomersPagedAsync(
        string? zoneId = null,
        string? role = null,
        string? status = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = BuildFilterQuery(zoneId, role, status, search);
        var totalCount = await query.CountAsync(cancellationToken);
        var desc = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);

        query = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "email" => desc ? query.OrderByDescending(u => u.Email) : query.OrderBy(u => u.Email),
            "role" => desc ? query.OrderByDescending(u => u.Role) : query.OrderBy(u => u.Role),
            "status" => desc ? query.OrderByDescending(u => u.Status) : query.OrderBy(u => u.Status),
            "joinedat" => desc ? query.OrderByDescending(u => u.JoinedAt) : query.OrderBy(u => u.JoinedAt),
            "metercount" => desc
                ? query.OrderByDescending(u => u.MeterCount ?? db.Meters.Count(m => m.OwnerId == u.Id))
                : query.OrderBy(u => u.MeterCount ?? db.Meters.Count(m => m.OwnerId == u.Id)),
            _ => desc ? query.OrderByDescending(u => u.Name) : query.OrderBy(u => u.Name)
        };

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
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

        return new PagedResultDto<CustomerDto>(items, page, pageSize, totalCount);
    }

    public async Task<CustomerDetailsDto?> GetCustomerByIdAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        var user = await db.AppUsers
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

    private IQueryable<MDMS.Domain.Entities.AppUser> BuildFilterQuery(
        string? zoneId,
        string? role,
        string? status,
        string? search)
    {
        var query = db.AppUsers.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(zoneId))
            query = query.Where(u => u.ZoneId == zoneId.Trim());

        if (!string.IsNullOrWhiteSpace(role))
            query = query.Where(u => u.Role.ToLower() == role.Trim().ToLower());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(u => u.Status.ToLower() == status.Trim().ToLower());

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(u =>
                u.Name.ToLower().Contains(term) ||
                u.Email.ToLower().Contains(term) ||
                u.Id.ToLower().Contains(term));
        }

        return query;
    }
}

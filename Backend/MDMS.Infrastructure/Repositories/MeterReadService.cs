using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class MeterReadService(ApplicationDbContext db) : IMeterReadService
{
    public async Task<IReadOnlyList<MeterDto>> GetMetersAsync(
        string? zoneId = null,
        string? ownerId = null,
        string? status = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        var query = BuildFilterQuery(zoneId, ownerId, status, search);

        return await query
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
    }

    public async Task<PagedResultDto<MeterDto>> GetMetersPagedAsync(
        string? zoneId = null,
        string? ownerId = null,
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

        var query = BuildFilterQuery(zoneId, ownerId, status, search);
        var totalCount = await query.CountAsync(cancellationToken);
        var desc = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);

        query = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "ownername" => desc ? query.OrderByDescending(m => m.OwnerName) : query.OrderBy(m => m.OwnerName),
            "zonename" => desc ? query.OrderByDescending(m => m.ZoneName) : query.OrderBy(m => m.ZoneName),
            "status" => desc ? query.OrderByDescending(m => m.Status) : query.OrderBy(m => m.Status),
            "lastreading" => desc ? query.OrderByDescending(m => m.LastReading) : query.OrderBy(m => m.LastReading),
            "installeddate" => desc ? query.OrderByDescending(m => m.InstalledDate) : query.OrderBy(m => m.InstalledDate),
            _ => desc ? query.OrderByDescending(m => m.Id) : query.OrderBy(m => m.Id)
        };

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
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

        return new PagedResultDto<MeterDto>(items, page, pageSize, totalCount);
    }

    public async Task<MeterDto?> GetMeterByIdAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        return await db.Meters
            .AsNoTracking()
            .Where(m => m.Id == id)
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
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<MeterReadingsResponseDto?> GetMeterReadingsAsync(
        string meterId,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var meterExists = await db.Meters
            .AsNoTracking()
            .AnyAsync(m => m.Id == meterId, cancellationToken);

        if (!meterExists)
            return null;

        var dailyQuery = db.Readings
            .AsNoTracking()
            .Where(r => r.MeterId == meterId);

        if (fromDate.HasValue)
            dailyQuery = dailyQuery.Where(r => r.Date >= fromDate.Value);

        if (toDate.HasValue)
            dailyQuery = dailyQuery.Where(r => r.Date <= toDate.Value);

        var dailyReadings = await dailyQuery
            .OrderByDescending(r => r.Date)
            .Select(r => new DailyReadingDto(
                r.Id,
                r.Date,
                r.Reading,
                r.Difference,
                r.Notes))
            .ToListAsync(cancellationToken);

        var hourlyReadings = await db.HourlyReadings
            .AsNoTracking()
            .Where(h => h.MeterId == meterId)
            .OrderBy(h => h.Timestamp)
            .Select(h => new HourlyReadingDto(
                h.Id,
                h.Timestamp,
                h.Reading,
                h.Consumption))
            .ToListAsync(cancellationToken);

        return new MeterReadingsResponseDto(meterId, dailyReadings, hourlyReadings);
    }

    public async Task<PagedResultDto<DailyReadingDto>?> GetMeterDailyReadingsPagedAsync(
        string meterId,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var meterExists = await db.Meters
            .AsNoTracking()
            .AnyAsync(m => m.Id == meterId, cancellationToken);

        if (!meterExists)
            return null;

        var dailyQuery = db.Readings
            .AsNoTracking()
            .Where(r => r.MeterId == meterId);

        if (fromDate.HasValue)
            dailyQuery = dailyQuery.Where(r => r.Date >= fromDate.Value);

        if (toDate.HasValue)
            dailyQuery = dailyQuery.Where(r => r.Date <= toDate.Value);

        var totalCount = await dailyQuery.CountAsync(cancellationToken);
        var asc = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);

        dailyQuery = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "reading" => asc ? dailyQuery.OrderBy(r => r.Reading) : dailyQuery.OrderByDescending(r => r.Reading),
            "difference" => asc ? dailyQuery.OrderBy(r => r.Difference) : dailyQuery.OrderByDescending(r => r.Difference),
            _ => asc ? dailyQuery.OrderBy(r => r.Date) : dailyQuery.OrderByDescending(r => r.Date)
        };

        var items = await dailyQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new DailyReadingDto(
                r.Id,
                r.Date,
                r.Reading,
                r.Difference,
                r.Notes))
            .ToListAsync(cancellationToken);

        return new PagedResultDto<DailyReadingDto>(items, page, pageSize, totalCount);
    }

    private IQueryable<MDMS.Domain.Entities.Meter> BuildFilterQuery(
        string? zoneId,
        string? ownerId,
        string? status,
        string? search)
    {
        var query = db.Meters.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(zoneId))
            query = query.Where(m => m.ZoneId == zoneId.Trim());

        if (!string.IsNullOrWhiteSpace(ownerId))
            query = query.Where(m => m.OwnerId == ownerId.Trim());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(m => m.Status.ToLower() == status.Trim().ToLower());

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(m =>
                m.Id.ToLower().Contains(term) ||
                m.OwnerName.ToLower().Contains(term) ||
                m.ZoneName.ToLower().Contains(term));
        }

        return query;
    }
}

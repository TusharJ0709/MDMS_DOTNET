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
        var query = db.Meters.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(zoneId))
            query = query.Where(m => m.ZoneId == zoneId.Trim());

        if (!string.IsNullOrWhiteSpace(ownerId))
            query = query.Where(m => m.OwnerId == ownerId.Trim());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(m => m.Status == status.Trim());

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(m =>
                m.Id.ToLower().Contains(term) ||
                m.OwnerName.ToLower().Contains(term) ||
                m.ZoneName.ToLower().Contains(term));
        }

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
}
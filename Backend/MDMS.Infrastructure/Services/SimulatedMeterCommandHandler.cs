using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class SimulatedMeterCommandHandler(ApplicationDbContext db) : ISimulatedMeterCommandHandler
{
    public async Task<(bool Succeeded, string? ResultPayload, string? ErrorMessage)> ExecuteAsync(
        string meterId, string commandType, CancellationToken ct = default)
    {
        var meter = await db.Meters.AsNoTracking().FirstOrDefaultAsync(m => m.Id == meterId, ct);
        if (meter is null)
            return (false, null, $"Meter '{meterId}' not found.");

        await Task.Delay(35, ct);

        if (commandType.Equals("PingMeter", StringComparison.OrdinalIgnoreCase))
        {
            if (!meter.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
                return (false, null, $"Meter '{meter.Id}' is {meter.Status} and unreachable.");

            return (true, "Reachable (latency 38ms)", null);
        }

        if (commandType.Equals("RequestLatestReading", StringComparison.OrdinalIgnoreCase))
        {
            if (!meter.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
                return (false, null, $"Meter '{meter.Id}' is {meter.Status}; cannot fetch live reading.");

            var latestDaily = await db.Readings
                .AsNoTracking()
                .Where(r => r.MeterId == meter.Id)
                .OrderByDescending(r => r.Date)
                .FirstOrDefaultAsync(ct);

            var reading = latestDaily?.Reading ?? meter.LastReading;
            var timestamp = latestDaily is not null
                ? latestDaily.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
                : meter.LastReadingAt;

            return (true, $"Latest reading: {reading:N2} kWh at {timestamp:yyyy-MM-dd HH:mm} UTC", null);
        }

        return (false, null, $"Unsupported command type '{commandType}'.");
    }
}

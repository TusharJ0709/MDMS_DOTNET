using System.Globalization;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MDMS.Infrastructure.Repositories;

public sealed class BillReadService(ApplicationDbContext db, IConfiguration? config = null) : IBillReadService
{
    public async Task<IReadOnlyList<BillDto>> GetBillsAsync(
        string? userId = null,
        string? meterId = null,
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.Bills.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(userId))
            query = query.Where(b => b.UserId == userId.Trim());

        if (!string.IsNullOrWhiteSpace(meterId))
            query = query.Where(b => b.MeterId == meterId.Trim());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(b => b.Status.ToLower() == status.Trim().ToLower());

        var rows = await query
            .OrderByDescending(b => b.Month)
            .ToListAsync(cancellationToken);

        return rows.Select(MapBillDto).ToList();
    }

    public async Task<PagedResultDto<BillDto>> GetBillsPagedAsync(
        string? userId = null,
        string? zoneId = null,
        string? meterId = null,
        string? status = null,
        string? month = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Bills.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(userId))
            query = query.Where(b => b.UserId == userId.Trim());

        if (!string.IsNullOrWhiteSpace(zoneId))
        {
            var trimmedZone = zoneId.Trim();
            query = query.Where(b => db.Meters.Any(m => m.Id == b.MeterId && m.ZoneId == trimmedZone));
        }

        if (!string.IsNullOrWhiteSpace(meterId))
            query = query.Where(b => b.MeterId == meterId.Trim());

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(b => b.Status.ToLower() == status.Trim().ToLower());

        if (!string.IsNullOrWhiteSpace(month))
            query = query.Where(b => b.Month == month.Trim());

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(b =>
                b.Id.ToLower().Contains(term) ||
                b.MeterId.ToLower().Contains(term) ||
                b.Month.ToLower().Contains(term) ||
                db.AppUsers.Any(u => u.Id == b.UserId && u.Name.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var desc = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase);
        var asc = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);

        query = (sortBy?.Trim().ToLowerInvariant()) switch
        {
            "amount" => asc ? query.OrderBy(b => b.Amount) : query.OrderByDescending(b => b.Amount),
            "duedate" => asc ? query.OrderBy(b => b.DueDate) : query.OrderByDescending(b => b.DueDate),
            "status" => desc ? query.OrderByDescending(b => b.Status) : query.OrderBy(b => b.Status),
            "meterid" => desc ? query.OrderByDescending(b => b.MeterId) : query.OrderBy(b => b.MeterId),
            _ => asc ? query.OrderBy(b => b.Month) : query.OrderByDescending(b => b.Month)
        };

        var rows = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(MapBillDto).ToList();
        return new PagedResultDto<BillDto>(items, page, pageSize, totalCount);
    }

    public async Task<BillDetailsDto?> GetBillByIdAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        var bill = await db.Bills
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

        if (bill is null)
            return null;

        var dailyBreakdown = await db.BillDays
            .AsNoTracking()
            .Where(d => d.BillId == bill.Id)
            .OrderBy(d => d.Date)
            .Select(d => new BillDayDto(
                d.Id,
                d.Date,
                d.Reading,
                d.Consumption,
                d.Cost))
            .ToListAsync(cancellationToken);

        var payments = await db.PaymentTransactions
            .AsNoTracking()
            .Where(t => t.BillId == bill.Id)
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new PaymentTransactionDto(
                t.Id, t.BillId, t.UserId, t.MeterId, t.ReferenceNumber,
                t.Amount, t.MethodLabel, t.Status, t.FailureReason, t.CreatedAt))
            .ToListAsync(cancellationToken);

        var (opening, closing, consumption, tariff, period, formula) = ResolveBreakdown(bill);
        return new BillDetailsDto(
            bill.Id,
            bill.UserId,
            bill.MeterId,
            bill.Month,
            bill.Amount,
            bill.DueDate,
            bill.Status,
            bill.PaidOn,
            dailyBreakdown,
            opening,
            closing,
            consumption,
            tariff,
            period,
            payments,
            formula);
    }

    private BillDto MapBillDto(MDMS.Domain.Entities.Bill b)
    {
        var (opening, closing, consumption, tariff, period, formula) = ResolveBreakdown(b);
        return new(
            b.Id,
            b.UserId,
            b.MeterId,
            b.Month,
            b.Amount,
            b.DueDate,
            b.Status,
            b.PaidOn,
            opening,
            closing,
            consumption,
            tariff,
            period,
            formula);
    }

    private (double Opening, double Closing, double Consumption, decimal Tariff, string Period, string Summary) ResolveBreakdown(MDMS.Domain.Entities.Bill b)
    {
        var configuredTariff = config is not null &&
            decimal.TryParse(config["Billing:FixedTariffPerKwh"], NumberStyles.Any, CultureInfo.InvariantCulture, out var rate) &&
            rate > 0
                ? rate
                : 5.0m;

        var tariff = b.TariffRate > 0 ? b.TariffRate : configuredTariff;
        var consumption = b.Consumption > 0
            ? b.Consumption
            : (b.Amount > 0 && tariff > 0
                ? Math.Round((double)(b.Amount / tariff), 2, MidpointRounding.AwayFromZero)
                : 0);
        var opening = b.OpeningReading;
        var closing = b.ClosingReading > 0
            ? b.ClosingReading
            : (consumption > 0 ? Math.Round(opening + consumption, 2, MidpointRounding.AwayFromZero) : 0);
        var period = string.IsNullOrWhiteSpace(b.BillingPeriod) ? b.Month : b.BillingPeriod;
        var summary = $"{consumption:N2} kWh x INR {tariff:N2} / kWh = INR {b.Amount:N2}";
        return (opening, closing, consumption, tariff, period, summary);
    }
}

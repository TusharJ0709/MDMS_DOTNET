using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class BillReadService(ApplicationDbContext db) : IBillReadService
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

        return await query
            .OrderByDescending(b => b.Month)
            .Select(b => new BillDto(
                b.Id,
                b.UserId,
                b.MeterId,
                b.Month,
                b.Amount,
                b.DueDate,
                b.Status,
                b.PaidOn))
            .ToListAsync(cancellationToken);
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

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(b => new BillDto(
                b.Id,
                b.UserId,
                b.MeterId,
                b.Month,
                b.Amount,
                b.DueDate,
                b.Status,
                b.PaidOn))
            .ToListAsync(cancellationToken);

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
            bill.OpeningReading,
            bill.ClosingReading,
            bill.Consumption,
            bill.TariffRate,
            string.IsNullOrWhiteSpace(bill.BillingPeriod) ? bill.Month : bill.BillingPeriod,
            payments);
    }
}

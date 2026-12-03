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
            query = query.Where(b => b.Status == status.Trim());

        // Latest first per End-User Bills & Payments specification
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

        return new BillDetailsDto(
            bill.Id,
            bill.UserId,
            bill.MeterId,
            bill.Month,
            bill.Amount,
            bill.DueDate,
            bill.Status,
            bill.PaidOn,
            dailyBreakdown);
    }
}
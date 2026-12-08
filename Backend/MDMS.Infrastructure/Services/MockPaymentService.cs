using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class MockPaymentService(
    ApplicationDbContext db,
    ICurrentUserContext currentUser,
    IZoneScopeResolver zoneScope,
    IAuditLogger auditLogger) : IMockPaymentService
{
    private static readonly HashSet<string> AllowedMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "UPI", "Card", "Net Banking"
    };

    public async Task<MockPaymentResultDto> ProcessMockPaymentAsync(string billId, MockPaymentRequestDto request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(billId))
            return new MockPaymentResultDto(false, false, false, false, "Bill ID is required.", null);

        var bill = await db.Bills.FirstOrDefaultAsync(b => b.Id == billId.Trim(), ct);
        if (bill is null)
            return new MockPaymentResultDto(false, false, false, true, $"Bill '{billId}' was not found.", null);

        if (!currentUser.IsEndUser || !string.Equals(bill.UserId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return new MockPaymentResultDto(false, false, true, false, "Access denied: only the bill owner can pay this bill.", null);

        if (bill.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase))
            return new MockPaymentResultDto(false, true, false, false, "This bill is already Paid.", null);

        var method = string.IsNullOrWhiteSpace(request.MethodLabel)
            ? "UPI"
            : AllowedMethods.FirstOrDefault(m => m.Equals(request.MethodLabel.Trim(), StringComparison.OrdinalIgnoreCase))
              ?? request.MethodLabel.Trim();

        var reference = $"PAY-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        var succeeded = !request.SimulateFailure;

        var tx = new PaymentTransaction
        {
            Id = $"TXN-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            BillId = bill.Id,
            UserId = bill.UserId,
            MeterId = bill.MeterId,
            ReferenceNumber = reference,
            Amount = bill.Amount,
            MethodLabel = method,
            Status = succeeded ? "Succeeded" : "Failed",
            FailureReason = succeeded ? null : "Simulated payment gateway failure.",
            CreatedAt = DateTime.UtcNow
        };

        db.PaymentTransactions.Add(tx);

        if (succeeded)
        {
            bill.Status = "Paid";
            bill.PaidOn = DateOnly.FromDateTime(DateTime.UtcNow);

            db.Notifications.Add(new AppNotification
            {
                Id = $"ntf-{Guid.NewGuid().ToString("N")[..6]}",
                UserId = bill.UserId,
                Title = $"Payment Received — {bill.Month}",
                Message = $"Bill {bill.Id} for ₹{bill.Amount:N2} via {method} ({reference}) succeeded on {bill.PaidOn:yyyy-MM-dd}.",
                Type = "billing",
                Read = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync(ct);
        await auditLogger.LogAsync("MockPayment",
            $"Bill:{bill.Id} Method:{method} Ref:{reference} Status:{tx.Status}",
            succeeded ? "Success" : "Failed", ct);

        var txDto = new PaymentTransactionDto(
            tx.Id, tx.BillId, tx.UserId, tx.MeterId, tx.ReferenceNumber,
            tx.Amount, tx.MethodLabel, tx.Status, tx.FailureReason, tx.CreatedAt);

        return new MockPaymentResultDto(
            succeeded,
            false,
            false,
            false,
            tx.FailureReason,
            txDto,
            bill.Status,
            bill.PaidOn);
    }

    public async Task<(bool NotFound, bool Forbidden, IReadOnlyList<PaymentTransactionDto> Items)> GetBillPaymentsAsync(string billId, CancellationToken ct = default)
    {
        var bill = await db.Bills.AsNoTracking().FirstOrDefaultAsync(b => b.Id == billId.Trim(), ct);
        if (bill is null)
            return (true, false, []);

        if (currentUser.IsEndUser && !string.Equals(bill.UserId, currentUser.DomainUserId, StringComparison.OrdinalIgnoreCase))
            return (false, true, []);

        if (currentUser.IsZoneAdmin)
        {
            var adminZoneId = await zoneScope.ResolveZoneAdminZoneIdAsync(ct);
            var meterZone = await db.Meters.AsNoTracking()
                .Where(m => m.Id == bill.MeterId)
                .Select(m => m.ZoneId)
                .FirstOrDefaultAsync(ct);

            if (string.IsNullOrWhiteSpace(adminZoneId) ||
                !string.Equals(meterZone, adminZoneId, StringComparison.OrdinalIgnoreCase))
            {
                return (false, true, []);
            }
        }

        var items = await db.PaymentTransactions
            .AsNoTracking()
            .Where(t => t.BillId == bill.Id)
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new PaymentTransactionDto(
                t.Id, t.BillId, t.UserId, t.MeterId, t.ReferenceNumber,
                t.Amount, t.MethodLabel, t.Status, t.FailureReason, t.CreatedAt))
            .ToListAsync(ct);

        return (false, false, items);
    }
}

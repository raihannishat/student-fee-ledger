using System.Globalization;
using FeeLedger.Api.Domain;
using FeeLedger.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FeeLedger.Api.Features.Reports;

public record CollectionPaymentDto(
    Guid PaymentId, string ReceiptNo, Guid StudentId, string StudentName, long Amount, DateTimeOffset ReceivedAt);

public record CollectionReversalDto(
    Guid ReversalId, Guid PaymentId, string ReceiptNo, Guid StudentId, string StudentName,
    long Amount, string Reason, DateTimeOffset ReversedAt, DateOnly PaymentDate);

public record CollectionReportDto(
    Guid BranchId, string BranchName, int BranchCode, DateOnly Date,
    int PaymentCount, long TotalCollected, int ReversalCount, long TotalReversed, long NetCollection,
    IReadOnlyList<CollectionPaymentDto> Payments, IReadOnlyList<CollectionReversalDto> Reversals);

[ApiController]
public class CollectionsController(LedgerDbContext db, RedisCache cache, TimeProvider clock) : ControllerBase
{
    /// <summary>
    /// Daily collection for one branch. A payment counts on the Bangladesh date of its receivedAt; a reversal
    /// counts on the date it was made, at the original payment's branch. So a past day's report never changes.
    /// </summary>
    [HttpGet("branches/{branchId:guid}/collections")]
    [ProducesResponseType(typeof(CollectionReportDto), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 400)]
    [ProducesResponseType(typeof(ProblemDetails), 404)]
    public async Task<CollectionReportDto> Get(Guid branchId, [FromQuery] string? date, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            throw ApiException.Validation("date", "Date must be in YYYY-MM-DD format.");

        var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == branchId, ct)
                     ?? throw ApiException.NotFound("Branch");

        // A closed day can no longer change (payments must be dated today, reversals count on their own day),
        // so its report is cached. The grace period covers a transaction that started just before midnight.
        var closed = clock.GetUtcNow() >= DhakaTime.StartOfDayUtc(day.AddDays(1)) + ClosedDayGrace;
        return closed
            ? await cache.GetOrCreateAsync(CacheKeys.Collections(branchId, day), TimeSpan.FromDays(7),
                () => BuildReport(branch, day, ct))
            : await BuildReport(branch, day, ct);
    }

    public static readonly TimeSpan ClosedDayGrace = TimeSpan.FromMinutes(5);

    private async Task<CollectionReportDto> BuildReport(Branch branch, DateOnly day, CancellationToken ct)
    {
        var branchId = branch.Id;

        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.BranchId == branchId && p.BusinessDate == day)
            .OrderBy(p => p.ReceiptNo)
            .Select(p => new CollectionPaymentDto(p.Id, p.ReceiptNo, p.StudentId, p.Student!.Name, p.Amount, p.ReceivedAt))
            .ToListAsync(ct);

        var reversals = await (
                from r in db.PaymentReversals.AsNoTracking()
                join p in db.Payments on r.PaymentId equals p.Id
                where r.BranchId == branchId && r.BusinessDate == day
                orderby r.ReversedAt
                select new CollectionReversalDto(r.Id, p.Id, p.ReceiptNo, p.StudentId, p.Student!.Name,
                    r.Amount, r.Reason, r.ReversedAt, p.BusinessDate))
            .ToListAsync(ct);

        var collected = payments.Sum(p => p.Amount);
        var reversed = reversals.Sum(r => r.Amount);
        return new CollectionReportDto(branch.Id, branch.Name, branch.Code, day,
            payments.Count, collected, reversals.Count, reversed, collected - reversed, payments, reversals);
    }
}

using FeeLedger.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FeeLedger.Api.Features.Reports;

public record BranchReceiptAuditDto(
    Guid BranchId, int BranchCode, string BranchName,
    long LastIssuedSequence, long ReceiptCount, string? FirstReceipt, string? LastReceipt,
    long ReversedCount, long MissingCount, IReadOnlyList<string> MissingReceipts, bool Ok);

public record ReceiptAuditDto(DateTimeOffset CheckedAt, bool AllOk, IReadOnlyList<BranchReceiptAuditDto> Branches);

/// <summary>
/// What an auditor would check by hand: for every branch, receipts 1..N all exist exactly once
/// (N = the branch counter), so no number was skipped and none was issued twice.
/// </summary>
[ApiController]
public class ReceiptAuditController(LedgerDbContext db, TimeProvider clock) : ControllerBase
{
    private sealed record Row(Guid BranchId, int Code, string Name, long LastSequence, long ReceiptCount,
        long? MinSeq, long? MaxSeq, long Reversed, long Missing);

    [HttpGet("receipts/audit")]
    public async Task<ReceiptAuditDto> Get(CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<Row>($"""
            -- Column names are snake_case to match the context's naming convention.
            SELECT b.id AS branch_id, b.code AS code, b.name AS name, c.last_sequence AS last_sequence,
                   count(p.id) AS receipt_count,
                   min(right(p.receipt_no, 7)::bigint) AS min_seq,
                   max(right(p.receipt_no, 7)::bigint) AS max_seq,
                   count(r.id) AS reversed,
                   c.last_sequence - count(DISTINCT p.receipt_no) AS missing
              FROM branches b
              JOIN branch_receipt_counters c ON c.branch_id = b.id
              LEFT JOIN payments p ON p.branch_id = b.id
              LEFT JOIN payment_reversals r ON r.payment_id = p.id
             GROUP BY b.id, b.code, b.name, c.last_sequence
             ORDER BY b.code
            """).ToListAsync(ct);

        var result = new List<BranchReceiptAuditDto>();
        foreach (var row in rows)
        {
            var missing = new List<string>();
            if (row.Missing != 0)
            {
                // Only runs when something is wrong, so the series scan is not a concern.
                missing = await db.Database.SqlQuery<string>($"""
                    SELECT lpad({row.Code}::text, 3, '0') || lpad(s::text, 7, '0') AS "Value"
                      FROM generate_series(1::bigint, {row.LastSequence}) s
                     WHERE NOT EXISTS (SELECT 1 FROM payments p
                                        WHERE p.branch_id = {row.BranchId}
                                          AND p.receipt_no = lpad({row.Code}::text, 3, '0') || lpad(s::text, 7, '0'))
                     ORDER BY s LIMIT 100
                    """).ToListAsync(ct);
            }

            var ok = row.Missing == 0 && row.ReceiptCount == row.LastSequence
                     && (row.ReceiptCount == 0 || (row.MinSeq == 1 && row.MaxSeq == row.LastSequence));
            result.Add(new BranchReceiptAuditDto(row.BranchId, row.Code, row.Name, row.LastSequence, row.ReceiptCount,
                row.MinSeq is { } min ? $"{row.Code:D3}{min:D7}" : null,
                row.MaxSeq is { } max ? $"{row.Code:D3}{max:D7}" : null,
                row.Reversed, Math.Max(row.Missing, 0), missing, ok));
        }

        return new ReceiptAuditDto(clock.GetUtcNow(), result.All(r => r.Ok), result);
    }
}

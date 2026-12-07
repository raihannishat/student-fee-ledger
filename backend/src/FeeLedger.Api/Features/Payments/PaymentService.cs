using FeeLedger.Api.Domain;
using FeeLedger.Api.Features.Students;
using FeeLedger.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace FeeLedger.Api.Features.Payments;

public record TakePaymentRequest(
    Guid? BranchId,
    long? Amount,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(DhakaDateTimeOffsetConverter))]
    DateTimeOffset? ReceivedAt);
public record ReversePaymentRequest(string? Reason, Guid? BranchId);

public record PaymentResult(PaymentDto Payment, long TotalPayable, long TotalPaid, long Due, bool Replayed);
public record ReversalResult(ReversalDto Reversal, long TotalPayable, long TotalPaid, long Due, bool Replayed);

/// <summary>
/// Every payment and reversal runs in one transaction that first locks the student row
/// (serializing all money movements for that student, across app instances) and, for payments,
/// then the branch receipt counter row. Lock order is always student -> counter, so no deadlocks.
/// </summary>
public class PaymentService(LedgerDbContext db, TimeProvider clock)
{
    /// <summary>Tolerated difference between a cashier PC's clock and the server's.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    public async Task<PaymentResult> TakePaymentAsync(Guid studentId, TakePaymentRequest request, string idempotencyKey,
        CancellationToken ct)
    {
        var errors = new ValidationErrors();
        if (request.BranchId is null) errors.Add("branchId", "Select the branch taking this payment.");
        if (request.Amount is null) errors.Add("amount", "Amount is required.");
        else if (request.Amount <= 0) errors.Add("amount", "Amount must be greater than zero.");
        errors.ThrowIfAny();

        var existing = await FindPaymentByKey(idempotencyKey, ct);
        if (existing is not null) return await Replay(existing, studentId, request, ct);

        var now = clock.GetUtcNow();
        var receivedAt = (request.ReceivedAt ?? now).ToUniversalTime();
        ValidateReceivedAt(receivedAt, now);

        var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == request.BranchId, ct)
                     ?? throw ApiException.NotFound("Branch");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var student = await LockStudent(studentId, ct);

        if (receivedAt < student.CreatedAt.Add(-ClockSkew))
            throw ApiException.Validation("receivedAt", "Payment time cannot be before the student's admission.");

        var amount = request.Amount!.Value;
        if (amount > student.Due)
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, "AMOUNT_EXCEEDS_DUE",
                student.Due == 0
                    ? "This student has no due left."
                    : $"Amount {amount:N0} is more than the remaining due of {student.Due:N0}.",
                details: new Dictionary<string, object?> { ["due"] = student.Due });
        }

        // Taken only after every check has passed, and inside the same transaction as the insert:
        // if anything later fails, the rollback also returns the number, so receipts stay gapless.
        var sequence = await NextReceiptSequence(branch.Id, ct);

        var payment = new Payment
        {
            Id = Uuid7.NewGuid(),
            StudentId = student.Id,
            BranchId = branch.Id,
            ReceiptNo = ReceiptNumber.Format(branch.Code, sequence),
            Amount = amount,
            ReceivedAt = receivedAt,
            BusinessDate = DhakaTime.ToBusinessDate(receivedAt),
            CreatedAt = now,
            IdempotencyKey = idempotencyKey
        };
        db.Payments.Add(payment);
        student.TotalPaid += amount;

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ix_payments_idempotency_key"))
        {
            // The same request raced in twice; the other one won. Return its result.
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            var winner = await FindPaymentByKey(idempotencyKey, ct)
                         ?? throw new InvalidOperationException("Idempotency key conflict without a stored payment.");
            return await Replay(winner, studentId, request, ct);
        }

        return new PaymentResult(payment.ToDto(new Dictionary<Guid, string> { [branch.Id] = branch.Name }),
            student.TotalPayable, student.TotalPaid, student.Due, Replayed: false);
    }

    public async Task<ReversalResult> ReverseAsync(Guid paymentId, ReversePaymentRequest request, string idempotencyKey,
        CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length == 0) throw ApiException.Validation("reason", "Write the reason for this reversal.");
        if (reason.Length > 500) throw ApiException.Validation("reason", "Reason must be at most 500 characters.");

        var existing = await FindReversalByKey(idempotencyKey, ct);
        if (existing is not null)
        {
            if (existing.PaymentId != paymentId) throw KeyReused();
            return await ReversalResultFor(existing, replayed: true, ct);
        }

        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == paymentId, ct)
                      ?? throw ApiException.NotFound("Payment");
        if (request.BranchId is { } requestedAt && !await db.Branches.AnyAsync(b => b.Id == requestedAt, ct))
            throw ApiException.NotFound("Branch");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var student = await LockStudent(payment.StudentId, ct);

        if (await db.PaymentReversals.AnyAsync(r => r.PaymentId == paymentId, ct)) throw AlreadyReversed();

        var now = clock.GetUtcNow();
        var reversal = new PaymentReversal
        {
            Id = Uuid7.NewGuid(),
            PaymentId = payment.Id,
            BranchId = payment.BranchId,
            RequestedAtBranchId = request.BranchId,
            Amount = payment.Amount,
            Reason = reason,
            ReversedAt = now,
            BusinessDate = DhakaTime.ToBusinessDate(now),
            IdempotencyKey = idempotencyKey
        };
        db.PaymentReversals.Add(reversal);
        student.TotalPaid -= payment.Amount;

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ix_payment_reversals_idempotency_key"))
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            var winner = await FindReversalByKey(idempotencyKey, ct)
                         ?? throw new InvalidOperationException("Idempotency key conflict without a stored reversal.");
            return await ReversalResultFor(winner, replayed: true, ct);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ix_payment_reversals_payment_id"))
        {
            throw AlreadyReversed();
        }

        return await ReversalResultFor(reversal, replayed: false, ct);
    }

    private static void ValidateReceivedAt(DateTimeOffset receivedAt, DateTimeOffset now)
    {
        if (receivedAt > now + ClockSkew)
            throw ApiException.Validation("receivedAt", "Payment time cannot be in the future.");

        // Closed days are never reopened: a late entry would change a report that was already reconciled.
        if (DhakaTime.ToBusinessDate(receivedAt) != DhakaTime.ToBusinessDate(now))
            throw ApiException.Validation("receivedAt", "Payment time must be today (Bangladesh time).");
    }

    private async Task<Student> LockStudent(Guid studentId, CancellationToken ct)
    {
        var rows = await db.Students
            .FromSql($"SELECT * FROM students WHERE id = {studentId} FOR UPDATE")
            .ToListAsync(ct);
        return rows.SingleOrDefault() ?? throw ApiException.NotFound("Student");
    }

    private async Task<long> NextReceiptSequence(Guid branchId, CancellationToken ct)
    {
        var next = await db.Database.SqlQuery<long>($"""
            UPDATE branch_receipt_counters
               SET last_sequence = last_sequence + 1
             WHERE branch_id = {branchId}
         RETURNING last_sequence AS "Value"
         """).ToListAsync(ct);

        var sequence = next.Single();
        if (sequence > ReceiptNumber.MaxSequence)
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, "RECEIPT_NUMBERS_EXHAUSTED",
                "This branch has used all available receipt numbers.");
        }
        return sequence;
    }

    private Task<Payment?> FindPaymentByKey(string key, CancellationToken ct) =>
        db.Payments.AsNoTracking().Include(p => p.Reversal).FirstOrDefaultAsync(p => p.IdempotencyKey == key, ct);

    private Task<PaymentReversal?> FindReversalByKey(string key, CancellationToken ct) =>
        db.PaymentReversals.AsNoTracking().FirstOrDefaultAsync(r => r.IdempotencyKey == key, ct);

    private async Task<PaymentResult> Replay(Payment payment, Guid studentId, TakePaymentRequest request, CancellationToken ct)
    {
        if (payment.StudentId != studentId || payment.BranchId != request.BranchId || payment.Amount != request.Amount)
            throw KeyReused();

        var student = await db.Students.AsNoTracking().FirstAsync(s => s.Id == payment.StudentId, ct);
        var branchNames = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        return new PaymentResult(payment.ToDto(branchNames), student.TotalPayable, student.TotalPaid, student.Due,
            Replayed: true);
    }

    private async Task<ReversalResult> ReversalResultFor(PaymentReversal reversal, bool replayed, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().FirstAsync(p => p.Id == reversal.PaymentId, ct);
        var student = await db.Students.AsNoTracking().FirstAsync(s => s.Id == payment.StudentId, ct);
        var branchNames = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        return new ReversalResult(reversal.ToDto(payment.ReceiptNo, branchNames),
            student.TotalPayable, student.TotalPaid, student.Due, replayed);
    }

    private static ApiException AlreadyReversed() =>
        new(StatusCodes.Status409Conflict, "ALREADY_REVERSED", "This payment has already been reversed.");

    private static ApiException KeyReused() =>
        new(StatusCodes.Status422UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED",
            "This Idempotency-Key was already used for a different request.");
}

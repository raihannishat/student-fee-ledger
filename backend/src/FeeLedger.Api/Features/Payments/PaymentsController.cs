using FeeLedger.Api.Domain;
using FeeLedger.Api.Features.Students;
using FeeLedger.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;


namespace FeeLedger.Api.Features.Payments;

/// <summary>
/// Both endpoints accept an optional <c>Idempotency-Key</c> header. Repeating a request with the same key
/// (double click, network retry) returns the first result instead of creating a second payment or reversal.
/// </summary>
[ApiController]
public class PaymentsController(PaymentService payments, LedgerDbContext db) : ControllerBase
{
    /// <summary>Everything a printed receipt needs. The student's balance is as of now.</summary>
    [HttpGet("payments/{paymentId:guid}")]
    [ProducesResponseType(typeof(ReceiptDto), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 404)]
    public async Task<ReceiptDto> GetReceipt(Guid paymentId, CancellationToken ct)
    {
        var p = await db.Payments.AsNoTracking()
                    .Include(x => x.Reversal).Include(x => x.Branch)
                    .Include(x => x.Student).ThenInclude(s => s!.Program)
                    .FirstOrDefaultAsync(x => x.Id == paymentId, ct)
                ?? throw ApiException.NotFound("Payment");
        var branchNames = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);
        var s = p.Student!;

        return new ReceiptDto(p.Id, p.ReceiptNo, p.Amount, p.ReceivedAt, p.BusinessDate,
            p.BranchId, p.Branch!.Code, p.Branch.Name,
            s.Id, s.Name, s.Mobile, s.Program!.Name,
            s.TotalPayable, s.TotalPaid, s.Due,
            p.Reversal?.ToDto(p.ReceiptNo, branchNames));
    }

    private const string IdempotencyHeader = "Idempotency-Key";

    /// <summary>Takes a payment. 201 when created, 200 when the same Idempotency-Key is replayed, 422 when above the due.</summary>
    [HttpPost("students/{studentId:guid}/payments")]
    [EnableRateLimiting(HttpPipeline.WritePolicy)]
    [ProducesResponseType(typeof(PaymentResult), 201)]
    [ProducesResponseType(typeof(PaymentResult), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 400)]
    [ProducesResponseType(typeof(ProblemDetails), 404)]
    [ProducesResponseType(typeof(ProblemDetails), 422)]
    public async Task<ActionResult<PaymentResult>> TakePayment(Guid studentId, TakePaymentRequest request,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey, CancellationToken ct)
    {
        var result = await payments.TakePaymentAsync(studentId, request, Key(idempotencyKey), ct);
        return result.Replayed ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
    }

    /// <summary>Reverses a payment once. 409 if it was already reversed.</summary>
    [HttpPost("payments/{paymentId:guid}/reversal")]
    [EnableRateLimiting(HttpPipeline.WritePolicy)]
    [ProducesResponseType(typeof(ReversalResult), 201)]
    [ProducesResponseType(typeof(ReversalResult), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 400)]
    [ProducesResponseType(typeof(ProblemDetails), 404)]
    [ProducesResponseType(typeof(ProblemDetails), 409)]
    [ProducesResponseType(typeof(ProblemDetails), 422)]
    public async Task<ActionResult<ReversalResult>> Reverse(Guid paymentId, ReversePaymentRequest request,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey, CancellationToken ct)
    {
        var result = await payments.ReverseAsync(paymentId, request, Key(idempotencyKey), ct);
        return result.Replayed ? Ok(result) : StatusCode(StatusCodes.Status201Created, result);
    }

    private static string Key(string? header)
    {
        var key = header?.Trim();
        if (string.IsNullOrEmpty(key)) return Uuid7.NewGuid().ToString("N");
        if (key.Length > 100) throw ApiException.Validation(IdempotencyHeader, "Idempotency-Key must be at most 100 characters.");
        return key;
    }
}

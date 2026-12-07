using FeeLedger.Api.Domain;
using FeeLedger.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace FeeLedger.Api.Features.Branches;

public record CreateBranchRequest(string? Name);

public record BranchDto(Guid Id, int Code, string Name, DateTimeOffset CreatedAt)
{
    public static BranchDto From(Branch b) => new(b.Id, b.Code, b.Name, b.CreatedAt);
}

[ApiController]
[Route("branches")]
public class BranchesController(LedgerDbContext db, TimeProvider clock, RedisCache cache) : ControllerBase
{
    private const long BranchCodeLockKey = 7_301_202_613;

    [HttpGet]
    public Task<List<BranchDto>> List(CancellationToken ct) =>
        cache.GetOrCreateAsync(CacheKeys.Branches, TimeSpan.FromMinutes(10), () =>
            db.Branches.AsNoTracking()
                .OrderBy(b => b.Code)
                .Select(b => new BranchDto(b.Id, b.Code, b.Name, b.CreatedAt))
                .ToListAsync(ct));

    [HttpPost]

    [EnableRateLimiting(HttpPipeline.WritePolicy)]
    [ProducesResponseType(typeof(BranchDto), 201)]
    [ProducesResponseType(typeof(ProblemDetails), 400)]
    [ProducesResponseType(typeof(ProblemDetails), 409)]
    public async Task<ActionResult<BranchDto>> Create(CreateBranchRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        var errors = new ValidationErrors();
        if (name.Length == 0) errors.Add("name", "Branch name is required.");
        else if (name.Length > 100) errors.Add("name", "Branch name must be at most 100 characters.");
        errors.ThrowIfAny();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Serialize code allocation so two concurrent creates never pick the same code.
        await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock({BranchCodeLockKey})", ct);

        var lastCode = await db.Branches.MaxAsync(b => (int?)b.Code, ct) ?? ReceiptNumber.MinBranchCode - 1;
        if (lastCode >= ReceiptNumber.MaxBranchCode)
        {
            throw new ApiException(StatusCodes.Status422UnprocessableEntity, "BRANCH_LIMIT_REACHED",
                "No more branch codes are available.");
        }

        var branch = new Branch
        {
            Id = Uuid7.NewGuid(),
            Code = lastCode + 1,
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            CreatedAt = clock.GetUtcNow()
        };
        db.Branches.Add(branch);
        db.BranchReceiptCounters.Add(new BranchReceiptCounter { BranchId = branch.Id, LastSequence = 0 });

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "BRANCH_NAME_TAKEN",
                $"A branch named \"{name}\" already exists.");
        }

        await cache.InvalidateAsync(CacheKeys.Branches);

        return CreatedAtAction(nameof(List), null, BranchDto.From(branch));
    }
}

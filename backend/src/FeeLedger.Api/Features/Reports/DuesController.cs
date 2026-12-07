using FeeLedger.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FeeLedger.Api.Features.Reports;

public record ProgramDueDto(
    Guid ProgramId, string ProgramName, int StudentCount, int StudentsWithDue,
    long TotalPayable, long TotalPaid, long TotalDue);

public record BranchDueReportDto(
    Guid BranchId, string BranchName, int BranchCode,
    int StudentCount, long TotalPayable, long TotalPaid, long TotalDue,
    IReadOnlyList<ProgramDueDto> Programs);

[ApiController]
public class DuesController(LedgerDbContext db) : ControllerBase
{
    /// <summary>
    /// Outstanding dues of the students admitted at this branch, grouped by program.
    /// Payments are counted wherever they were taken; what matters is the student's admission branch.
    /// Always live (not cached): it changes with every payment.
    /// </summary>
    [HttpGet("branches/{branchId:guid}/dues")]
    [ProducesResponseType(typeof(BranchDueReportDto), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 404)]
    public async Task<BranchDueReportDto> Get(Guid branchId, CancellationToken ct)
    {
        var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == branchId, ct)
                     ?? throw ApiException.NotFound("Branch");

        var rows = await db.Students.AsNoTracking()
            .Where(s => s.BranchId == branchId)
            .GroupBy(s => s.ProgramId)
            .Select(g => new
            {
                ProgramId = g.Key,
                StudentCount = g.Count(),
                StudentsWithDue = g.Count(s => s.TotalPaid < s.TotalPayable),
                TotalPayable = g.Sum(s => s.TotalPayable),
                TotalPaid = g.Sum(s => s.TotalPaid)
            })
            .ToListAsync(ct);

        var ids = rows.Select(r => r.ProgramId).ToList();
        var names = await db.Programs.AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Name, ct);

        var programs = rows
            .Select(r => new ProgramDueDto(r.ProgramId, names[r.ProgramId], r.StudentCount, r.StudentsWithDue,
                r.TotalPayable, r.TotalPaid, r.TotalPayable - r.TotalPaid))
            .OrderByDescending(p => p.TotalDue).ThenBy(p => p.ProgramName)
            .ToList();

        return new BranchDueReportDto(branch.Id, branch.Name, branch.Code,
            programs.Sum(p => p.StudentCount), programs.Sum(p => p.TotalPayable), programs.Sum(p => p.TotalPaid),
            programs.Sum(p => p.TotalDue), programs);
    }
}

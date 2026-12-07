using FeeLedger.Api.Domain;
using FeeLedger.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace FeeLedger.Api.Features.Students;

[ApiController]
[Route("students")]
public class StudentsController(LedgerDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting(HttpPipeline.WritePolicy)]
    [ProducesResponseType(typeof(StudentDetailDto), 201)]
    [ProducesResponseType(typeof(ProblemDetails), 400)]
    [ProducesResponseType(typeof(ProblemDetails), 404)]
    [ProducesResponseType(typeof(ProblemDetails), 409)]
    public async Task<ActionResult<StudentDetailDto>> Create(CreateStudentRequest request, CancellationToken ct)
    {
        var errors = new ValidationErrors();

        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0) errors.Add("name", "Name is required.");
        else if (name.Length > 100) errors.Add("name", "Name must be at most 100 characters.");

        var mobile = MobileNumber.Normalize(request.Mobile);
        if (mobile is null) errors.Add("mobile", "Enter a valid Bangladeshi mobile number, e.g. 01712345678.");

        if (request.BranchId is null) errors.Add("branchId", "Select a branch.");
        if (request.ProgramId is null) errors.Add("programId", "Select a program.");

        var courseIds = request.CourseIds?.Distinct().ToList() ?? [];
        if (courseIds.Count == 0) errors.Add("courseIds", "Select at least one course.");

        var discount = request.DiscountPercent ?? 0m;
        if (!FeeCalculator.IsValidDiscountPercent(discount))
            errors.Add("discountPercent", "Discount must be between 0 and 100 with at most 2 decimal places.");
        errors.ThrowIfAny();

        var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == request.BranchId, ct)
                     ?? throw ApiException.NotFound("Branch");
        var program = await db.Programs.AsNoTracking().Include(p => p.Courses)
                          .FirstOrDefaultAsync(p => p.Id == request.ProgramId, ct)
                      ?? throw ApiException.NotFound("Program");

        var selected = program.Courses.Where(c => courseIds.Contains(c.Id)).ToList();
        if (selected.Count != courseIds.Count)
            throw ApiException.Validation("courseIds", "Some selected courses do not belong to this program.");

        // Fees are read once here and copied onto the student, so later fee changes don't affect this admission.
        var fees = FeeCalculator.Calculate(selected.Select(c => c.Fee), discount);
        var student = new Student
        {
            Id = Uuid7.NewGuid(),
            Name = name,
            Mobile = mobile!,
            ProgramId = program.Id,
            BranchId = branch.Id,
            DiscountPercent = discount,
            TotalFee = fees.TotalFee,
            TotalDiscount = fees.Discount,
            TotalPayable = fees.Payable,
            TotalPaid = 0,
            CreatedAt = clock.GetUtcNow(),
            Courses = selected.Select(c => new StudentCourse { CourseId = c.Id, CourseName = c.Name, Fee = c.Fee }).ToList()
        };
        db.Students.Add(student);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "STUDENT_ALREADY_ENROLLED",
                $"A student with mobile {mobile} is already enrolled in this program.");
        }

        return CreatedAtAction(nameof(Get), new { studentId = student.Id }, await LoadDetail(student.Id, ct));
    }

    [HttpGet]
    public async Task<PagedResult<StudentListItemDto>> List(
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = db.Students.AsNoTracking();
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var pattern = $"%{EscapeLike(term)}%";
            var digits = new string(term.Where(char.IsAsciiDigit).ToArray());
            query = digits.Length >= 3
                ? query.Where(s => EF.Functions.ILike(s.Name, pattern) || s.Mobile.Contains(digits))
                : query.Where(s => EF.Functions.ILike(s.Name, pattern));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(s => new StudentListItemDto(
                s.Id, s.Name, s.Mobile, s.ProgramId, s.Program!.Name, s.BranchId, s.Branch!.Name,
                s.TotalPayable, s.TotalPaid, s.TotalPayable - s.TotalPaid, s.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<StudentListItemDto>(items, total, page, pageSize);
    }

    [HttpGet("{studentId:guid}")]
    [ProducesResponseType(typeof(StudentDetailDto), 200)]
    [ProducesResponseType(typeof(ProblemDetails), 404)]
    public async Task<StudentDetailDto> Get(Guid studentId, CancellationToken ct) => await LoadDetail(studentId, ct);

    private async Task<StudentDetailDto> LoadDetail(Guid studentId, CancellationToken ct)
    {
        var s = await db.Students.AsNoTracking()
                    .Include(x => x.Program).Include(x => x.Branch).Include(x => x.Courses)
                    .FirstOrDefaultAsync(x => x.Id == studentId, ct)
                ?? throw ApiException.NotFound("Student");

        var payments = await db.Payments.AsNoTracking().Include(p => p.Reversal)
            .Where(p => p.StudentId == studentId)
            .OrderBy(p => p.CreatedAt).ThenBy(p => p.ReceiptNo)
            .ToListAsync(ct);
        var branchNames = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.Id, b => b.Name, ct);

        return new StudentDetailDto(
            s.Id, s.Name, s.Mobile, s.ProgramId, s.Program!.Name, s.BranchId, s.Branch!.Name,
            s.Courses.OrderBy(c => c.CourseName).Select(c => new StudentCourseDto(c.CourseId, c.CourseName, c.Fee)).ToList(),
            s.TotalFee, s.DiscountPercent, s.TotalDiscount, s.TotalPayable, s.TotalPaid, s.Due, s.CreatedAt,
            payments.Select(p => p.ToDto(branchNames)).ToList());
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}

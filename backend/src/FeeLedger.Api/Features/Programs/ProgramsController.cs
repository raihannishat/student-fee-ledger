using FeeLedger.Api.Domain;
using FeeLedger.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace FeeLedger.Api.Features.Programs;

public record CreateCourseRequest(string? Name, long? Fee);
public record CreateProgramRequest(string? Name, List<CreateCourseRequest>? Courses);
public record UpdateCourseFeeRequest(long? Fee);

public record CourseDto(Guid Id, string Name, long Fee, DateTimeOffset UpdatedAt)
{
    public static CourseDto From(Course c) => new(c.Id, c.Name, c.Fee, c.UpdatedAt);
}

public record ProgramDto(Guid Id, string Name, DateTimeOffset CreatedAt, IReadOnlyList<CourseDto> Courses)
{
    public static ProgramDto From(TrainingProgram p) =>
        new(p.Id, p.Name, p.CreatedAt, p.Courses.OrderBy(c => c.Name).Select(CourseDto.From).ToList());
}

[ApiController]
public class ProgramsController(LedgerDbContext db, TimeProvider clock, RedisCache cache) : ControllerBase
{
    public const long MaxFee = 10_000_000;

    [HttpGet("programs")]
    public Task<List<ProgramDto>> List(CancellationToken ct) =>
        cache.GetOrCreateAsync(CacheKeys.Programs, TimeSpan.FromMinutes(10), async () =>
        {
            var programs = await db.Programs.AsNoTracking()
                .Include(p => p.Courses)
                .OrderBy(p => p.Name)
                .ToListAsync(ct);
            return programs.Select(ProgramDto.From).ToList();
        });

    [HttpPost("programs")]

    [EnableRateLimiting(HttpPipeline.WritePolicy)]
    [ProducesResponseType(typeof(ProgramDto), 201)]
    [ProducesResponseType(typeof(ProblemDetails), 400)]
    [ProducesResponseType(typeof(ProblemDetails), 409)]
    public async Task<ActionResult<ProgramDto>> Create(CreateProgramRequest request, CancellationToken ct)
    {
        var name = request.Name?.Trim() ?? "";
        var errors = new ValidationErrors();
        if (name.Length == 0) errors.Add("name", "Program name is required.");
        else if (name.Length > 150) errors.Add("name", "Program name must be at most 150 characters.");

        var courses = request.Courses ?? [];
        if (courses.Count == 0) errors.Add("courses", "Add at least one course.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < courses.Count; i++)
        {
            var courseName = courses[i].Name?.Trim() ?? "";
            if (courseName.Length == 0) errors.Add($"courses[{i}].name", "Course name is required.");
            else if (courseName.Length > 100) errors.Add($"courses[{i}].name", "Course name must be at most 100 characters.");
            else if (!seen.Add(courseName)) errors.Add($"courses[{i}].name", $"Course \"{courseName}\" is listed twice.");

            ValidateFee(courses[i].Fee, $"courses[{i}].fee", errors);
        }
        errors.ThrowIfAny();

        var now = clock.GetUtcNow();
        var program = new TrainingProgram
        {
            Id = Uuid7.NewGuid(),
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            CreatedAt = now,
            Courses = courses.Select(c => new Course
            {
                Id = Uuid7.NewGuid(),
                Name = c.Name!.Trim(),
                Fee = c.Fee!.Value,
                UpdatedAt = now
            }).ToList()
        };
        db.Programs.Add(program);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            throw new ApiException(StatusCodes.Status409Conflict, "PROGRAM_NAME_TAKEN",
                $"A program named \"{name}\" already exists.");
        }

        await cache.InvalidateAsync(CacheKeys.Programs);

        return CreatedAtAction(nameof(List), null, ProgramDto.From(program));
    }

    /// <summary>
    /// Changes the fee for future admissions only. Enrolled students keep the fee
    /// snapshotted at admission, so their payable and due never move.
    /// </summary>
    [HttpPatch("courses/{courseId:guid}")]
    [ProducesResponseType(typeof(CourseDto), 200)]
    [EnableRateLimiting(HttpPipeline.WritePolicy)]
    [ProducesResponseType(typeof(ProblemDetails), 400)]
    [ProducesResponseType(typeof(ProblemDetails), 404)]
    public async Task<CourseDto> UpdateFee(Guid courseId, UpdateCourseFeeRequest request, CancellationToken ct)
    {
        var errors = new ValidationErrors();
        ValidateFee(request.Fee, "fee", errors);
        errors.ThrowIfAny();

        var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == courseId, ct)
                     ?? throw ApiException.NotFound("Course");

        course.Fee = request.Fee!.Value;
        course.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(CacheKeys.Programs);

        return CourseDto.From(course);
    }

    private static void ValidateFee(long? fee, string field, ValidationErrors errors)
    {
        if (fee is null) errors.Add(field, "Fee is required.");
        else if (fee < 0) errors.Add(field, "Fee cannot be negative.");
        else if (fee > MaxFee) errors.Add(field, $"Fee cannot be more than {MaxFee:N0}.");
    }
}

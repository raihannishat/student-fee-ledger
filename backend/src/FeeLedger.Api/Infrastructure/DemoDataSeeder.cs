using FeeLedger.Api.Domain;
using FeeLedger.Api.Features.Payments;
using Microsoft.EntityFrameworkCore;

namespace FeeLedger.Api.Infrastructure;

/// <summary>
/// Optional sample data (Seed:DemoData=true) so the screens are not empty on first run.
/// Runs only on an empty database, and goes through the same payment service as the API,
/// so receipts and balances follow every normal rule.
/// </summary>
public class DemoDataSeeder(LedgerDbContext db, PaymentService payments, TimeProvider clock, ILogger<DemoDataSeeder> logger)
{
    private const long SeedLockKey = 7_301_202_614;

    public async Task SeedIfEmptyAsync(CancellationToken ct = default)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_lock({SeedLockKey})", ct);
            if (await db.Branches.AnyAsync(ct)) return;
            await SeedAsync(ct);
            logger.LogInformation("Demo data created");
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_unlock({SeedLockKey})", ct);
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task SeedAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var dhanmondi = Branch(101, "Dhanmondi", now);
        var mirpur = Branch(102, "Mirpur", now);
        db.Branches.AddRange(dhanmondi, mirpur);
        db.BranchReceiptCounters.AddRange(
            new BranchReceiptCounter { BranchId = dhanmondi.Id },
            new BranchReceiptCounter { BranchId = mirpur.Id });

        var web = Program("Web Development - Spring 2027 Batch", now,
            ("Frontend", 5000), ("Backend", 7000), ("Database", 3000));
        var data = Program("Data Science - Spring 2027 Batch", now,
            ("Python", 6000), ("Statistics", 4500), ("Machine Learning", 9000));
        db.Programs.AddRange(web, data);

        var students = new[]
        {
            Student("Rahim Uddin", "01712345678", dhanmondi, web, 15m, now, "Frontend", "Backend"),
            Student("Nusrat Jahan", "01811223344", dhanmondi, data, 10m, now, "Python", "Statistics", "Machine Learning"),
            Student("Tanvir Hasan", "01912345670", mirpur, web, 0m, now, "Frontend", "Backend"),
            Student("Farhana Akter", "01556677889", mirpur, data, 12.5m, now, "Python", "Machine Learning"),
            Student("Sabbir Ahmed", "01611002200", dhanmondi, web, 20m, now, "Backend"),
        };
        db.Students.AddRange(students);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        async Task<Guid> Pay(Student s, Branch b, long amount) =>
            (await payments.TakePaymentAsync(s.Id, new TakePaymentRequest(b.Id, amount, null),
                Uuid7.NewGuid().ToString(), ct)).Payment.Id;

        var wrong = await Pay(students[0], dhanmondi, 3000);
        await Pay(students[0], dhanmondi, 5000);
        await Pay(students[1], dhanmondi, 6000);
        await Pay(students[1], mirpur, 4000);
        await Pay(students[2], mirpur, 12000);
        await Pay(students[3], mirpur, 2000);
        await payments.ReverseAsync(wrong, new ReversePaymentRequest("Entered wrong amount", dhanmondi.Id),
            Uuid7.NewGuid().ToString(), ct);
    }

    private static Branch Branch(int code, string name, DateTimeOffset now) => new()
    {
        Id = Uuid7.NewGuid(),
        Code = code,
        Name = name,
        NormalizedName = name.ToUpperInvariant(),
        CreatedAt = now
    };

    private static TrainingProgram Program(string name, DateTimeOffset now, params (string Name, long Fee)[] courses) => new()
    {
        Id = Uuid7.NewGuid(),
        Name = name,
        NormalizedName = name.ToUpperInvariant(),
        CreatedAt = now,
        Courses = courses.Select(c => new Course { Id = Uuid7.NewGuid(), Name = c.Name, Fee = c.Fee, UpdatedAt = now }).ToList()
    };

    private static Student Student(string name, string mobile, Branch branch, TrainingProgram program,
        decimal discount, DateTimeOffset now, params string[] courseNames)
    {
        var chosen = program.Courses.Where(c => courseNames.Contains(c.Name)).ToList();
        var fees = FeeCalculator.Calculate(chosen.Select(c => c.Fee), discount);
        var id = Uuid7.NewGuid();
        return new Student
        {
            Id = id,
            Name = name,
            Mobile = mobile,
            ProgramId = program.Id,
            BranchId = branch.Id,
            DiscountPercent = discount,
            TotalFee = fees.TotalFee,
            TotalDiscount = fees.Discount,
            TotalPayable = fees.Payable,
            CreatedAt = now.AddMinutes(-1),
            Courses = chosen.Select(c => new StudentCourse { StudentId = id, CourseId = c.Id, CourseName = c.Name, Fee = c.Fee })
                .ToList()
        };
    }
}

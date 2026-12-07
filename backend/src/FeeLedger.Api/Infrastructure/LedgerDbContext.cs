using FeeLedger.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace FeeLedger.Api.Infrastructure;

public class LedgerDbContext(DbContextOptions<LedgerDbContext> options) : DbContext(options)
{
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<BranchReceiptCounter> BranchReceiptCounters => Set<BranchReceiptCounter>();
    public DbSet<TrainingProgram> Programs => Set<TrainingProgram>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<StudentCourse> StudentCourses => Set<StudentCourse>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentReversal> PaymentReversals => Set<PaymentReversal>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var b = modelBuilder;
        b.Entity<Branch>(e =>
        {
            e.ToTable("branches");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.NormalizedName).HasMaxLength(100);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.NormalizedName).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("ck_branches_code", "code BETWEEN 101 AND 999"));
        });

        b.Entity<BranchReceiptCounter>(e =>
        {
            e.ToTable("branch_receipt_counters");
            e.HasKey(x => x.BranchId);
            e.HasOne<Branch>().WithOne().HasForeignKey<BranchReceiptCounter>(x => x.BranchId);
            e.ToTable(t => t.HasCheckConstraint("ck_counters_seq", "last_sequence BETWEEN 0 AND 9999999"));
        });

        b.Entity<TrainingProgram>(e =>
        {
            e.ToTable("programs");
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.NormalizedName).HasMaxLength(150);
            e.HasIndex(x => x.NormalizedName).IsUnique();
            e.HasMany(x => x.Courses).WithOne().HasForeignKey(x => x.ProgramId);
        });

        b.Entity<Course>(e =>
        {
            e.ToTable("courses");
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => new { x.ProgramId, x.Name }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("ck_courses_fee", "fee >= 0"));
        });

        b.Entity<Student>(e =>
        {
            e.ToTable("students", t =>
            {
                t.HasCheckConstraint("ck_students_discount", "discount_percent BETWEEN 0 AND 100");
                t.HasCheckConstraint("ck_students_amounts",
                    "total_fee >= 0 AND total_discount >= 0 AND total_payable = total_fee - total_discount");
                // Last line of defence against overpayment, whatever the application does.
                t.HasCheckConstraint("ck_students_paid", "total_paid BETWEEN 0 AND total_payable");
            });
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Mobile).HasMaxLength(11);
            e.Property(x => x.DiscountPercent).HasPrecision(5, 2);
            e.Ignore(x => x.Due);
            e.HasOne(x => x.Program).WithMany().HasForeignKey(x => x.ProgramId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Courses).WithOne().HasForeignKey(x => x.StudentId);
            e.HasIndex(x => new { x.Mobile, x.ProgramId }).IsUnique();
            e.HasIndex(x => x.BranchId);
            e.HasIndex(x => x.CreatedAt);
        });

        b.Entity<StudentCourse>(e =>
        {
            e.ToTable("student_courses", t => t.HasCheckConstraint("ck_student_courses_fee", "fee >= 0"));
            e.HasKey(x => new { x.StudentId, x.CourseId });
            e.Property(x => x.CourseName).HasMaxLength(100);
            e.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Payment>(e =>
        {
            e.ToTable("payments", t =>
            {
                t.HasCheckConstraint("ck_payments_amount", "amount > 0");
                t.HasCheckConstraint("ck_payments_receipt", "receipt_no ~ '^[0-9]{10}$'");
            });
            e.Property(x => x.ReceiptNo).HasMaxLength(10).IsFixedLength();
            e.Property(x => x.IdempotencyKey).HasMaxLength(100);
            e.HasIndex(x => x.ReceiptNo).IsUnique();
            e.HasIndex(x => x.IdempotencyKey).IsUnique();
            e.HasIndex(x => new { x.BranchId, x.BusinessDate });
            e.HasIndex(x => x.StudentId);
            e.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Reversal).WithOne().HasForeignKey<PaymentReversal>(x => x.PaymentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PaymentReversal>(e =>
        {
            e.ToTable("payment_reversals", t => t.HasCheckConstraint("ck_reversals_amount", "amount > 0"));
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.IdempotencyKey).HasMaxLength(100);
            // One reversal per payment, enforced by the database.
            e.HasIndex(x => x.PaymentId).IsUnique();
            e.HasIndex(x => x.IdempotencyKey).IsUnique();
            e.HasIndex(x => new { x.BranchId, x.BusinessDate });
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Branch>().WithMany().HasForeignKey(x => x.RequestedAtBranchId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

namespace FeeLedger.Api.Domain;

public class Branch
{
    public Guid Id { get; set; }
    public int Code { get; set; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// One row per branch. Incremented inside the payment transaction, so a rolled-back
/// payment also rolls back its number and receipts stay gapless.
/// </summary>
public class BranchReceiptCounter
{
    public Guid BranchId { get; set; }
    public long LastSequence { get; set; }
}

public class TrainingProgram
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public List<Course> Courses { get; set; } = [];
}

public class Course
{
    public Guid Id { get; set; }
    public Guid ProgramId { get; set; }
    public string Name { get; set; } = "";
    public long Fee { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class Student
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Mobile { get; set; } = "";
    public Guid ProgramId { get; set; }
    public TrainingProgram? Program { get; set; }
    /// <summary>Branch where the student was admitted. Payments may be taken at any branch.</summary>
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    public decimal DiscountPercent { get; set; }

    // Fixed at admission; later course fee changes never touch these.
    public long TotalFee { get; set; }
    public long TotalDiscount { get; set; }
    public long TotalPayable { get; set; }

    /// <summary>Sum of non-reversed payments. Only changed while the student row is locked.</summary>
    public long TotalPaid { get; set; }
    public long Due => TotalPayable - TotalPaid;

    public DateTimeOffset CreatedAt { get; set; }
    public List<StudentCourse> Courses { get; set; } = [];
}

public class StudentCourse
{
    public Guid StudentId { get; set; }
    public Guid CourseId { get; set; }
    public string CourseName { get; set; } = "";
    /// <summary>Course fee at the moment of admission.</summary>
    public long Fee { get; set; }
}

/// <summary>Immutable once written. Mistakes are corrected with a <see cref="PaymentReversal"/>.</summary>
public class Payment
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }
    /// <summary>Branch whose counter took the money.</summary>
    public Guid BranchId { get; set; }
    public Branch? Branch { get; set; }
    public string ReceiptNo { get; set; } = "";
    public long Amount { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    /// <summary>Asia/Dhaka date of <see cref="ReceivedAt"/>; the day this payment is counted in collections.</summary>
    public DateOnly BusinessDate { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public PaymentReversal? Reversal { get; set; }
}

public class PaymentReversal
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    /// <summary>Always the original payment's branch: reversals are reported where the money was taken.</summary>
    public Guid BranchId { get; set; }
    /// <summary>Branch selected in the UI when the reversal was made (audit only).</summary>
    public Guid? RequestedAtBranchId { get; set; }
    public long Amount { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset ReversedAt { get; set; }
    /// <summary>Asia/Dhaka date of <see cref="ReversedAt"/>; the day this reversal is counted in collections.</summary>
    public DateOnly BusinessDate { get; set; }
    public string IdempotencyKey { get; set; } = "";
}

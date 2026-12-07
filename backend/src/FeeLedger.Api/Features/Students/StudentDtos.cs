using FeeLedger.Api.Domain;

namespace FeeLedger.Api.Features.Students;

public record CreateStudentRequest(
    string? Name, string? Mobile, Guid? BranchId, Guid? ProgramId, List<Guid>? CourseIds, decimal? DiscountPercent);

public record StudentListItemDto(
    Guid Id, string Name, string Mobile,
    Guid ProgramId, string ProgramName, Guid BranchId, string BranchName,
    long TotalPayable, long TotalPaid, long Due, DateTimeOffset CreatedAt);

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public record StudentCourseDto(Guid CourseId, string Name, long Fee);

public record ReversalDto(
    Guid Id, Guid PaymentId, string ReceiptNo, Guid BranchId, string BranchName,
    long Amount, string Reason, DateTimeOffset ReversedAt, DateOnly BusinessDate);

public record PaymentDto(
    Guid Id, string ReceiptNo, Guid StudentId, Guid BranchId, string BranchName,
    long Amount, DateTimeOffset ReceivedAt, DateOnly BusinessDate, DateTimeOffset CreatedAt, ReversalDto? Reversal);

public record ReceiptDto(
    Guid PaymentId, string ReceiptNo, long Amount, DateTimeOffset ReceivedAt, DateOnly BusinessDate,
    Guid BranchId, int BranchCode, string BranchName,
    Guid StudentId, string StudentName, string StudentMobile, string ProgramName,
    long TotalPayable, long TotalPaid, long Due, ReversalDto? Reversal);

public record StudentDetailDto(
    Guid Id, string Name, string Mobile,
    Guid ProgramId, string ProgramName, Guid BranchId, string BranchName,
    IReadOnlyList<StudentCourseDto> Courses,
    long TotalFee, decimal DiscountPercent, long TotalDiscount, long TotalPayable,
    long TotalPaid, long Due, DateTimeOffset CreatedAt,
    IReadOnlyList<PaymentDto> Payments);

public static class StudentMapping
{
    public static PaymentDto ToDto(this Payment p, IReadOnlyDictionary<Guid, string> branchNames) =>
        new(p.Id, p.ReceiptNo, p.StudentId, p.BranchId, branchNames.GetValueOrDefault(p.BranchId, ""),
            p.Amount, p.ReceivedAt, p.BusinessDate, p.CreatedAt,
            p.Reversal is { } r ? r.ToDto(p.ReceiptNo, branchNames) : null);

    public static ReversalDto ToDto(this PaymentReversal r, string receiptNo, IReadOnlyDictionary<Guid, string> branchNames) =>
        new(r.Id, r.PaymentId, receiptNo, r.BranchId, branchNames.GetValueOrDefault(r.BranchId, ""),
            r.Amount, r.Reason, r.ReversedAt, r.BusinessDate);
}

using System.Globalization;

namespace FeeLedger.Api.Domain;

/// <summary>
/// 10-digit receipt number: 3-digit branch code (101-999) followed by a 7-digit per-branch sequence.
/// Example: branch 101, first receipt => 1010000001.
/// </summary>
public static class ReceiptNumber
{
    public const int MinBranchCode = 101;
    public const int MaxBranchCode = 999;
    public const long MaxSequence = 9_999_999;

    public static string Format(int branchCode, long sequence)
    {
        if (branchCode is < MinBranchCode or > MaxBranchCode)
            throw new ArgumentOutOfRangeException(nameof(branchCode));
        if (sequence is < 1 or > MaxSequence)
            throw new ArgumentOutOfRangeException(nameof(sequence));

        return $"{branchCode:D3}{sequence:D7}";
    }

    public static (int BranchCode, long Sequence) Parse(string receiptNo)
    {
        if (receiptNo.Length != 10 || !receiptNo.All(char.IsAsciiDigit))
            throw new FormatException("Receipt number must be exactly 10 digits.");

        return (int.Parse(receiptNo[..3], CultureInfo.InvariantCulture), long.Parse(receiptNo[3..], CultureInfo.InvariantCulture));
    }
}

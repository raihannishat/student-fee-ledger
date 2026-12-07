using System.Text.RegularExpressions;

namespace FeeLedger.Api.Domain;

public static partial class MobileNumber
{
    /// <summary>
    /// Normalizes a Bangladeshi mobile number to the 11-digit local form (01XXXXXXXXX).
    /// Accepts spaces, dashes and a +880 / 880 prefix. Returns null if it is not a valid number.
    /// </summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;

        var digits = new string(input.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        if (digits.StartsWith('+')) digits = digits[1..];
        if (digits.StartsWith("880", StringComparison.Ordinal)) digits = digits[2..];

        return LocalMobile().IsMatch(digits) ? digits : null;
    }

    [GeneratedRegex(@"^01[3-9][0-9]{8}$")]
    private static partial Regex LocalMobile();
}

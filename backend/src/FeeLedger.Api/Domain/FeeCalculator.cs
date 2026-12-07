namespace FeeLedger.Api.Domain;

public readonly record struct FeeBreakdown(long TotalFee, long Discount, long Payable);

public static class FeeCalculator
{
    public const decimal MaxDiscountPercent = 100m;

    public static bool IsValidDiscountPercent(decimal percent) =>
        percent >= 0m && percent <= MaxDiscountPercent && decimal.Round(percent, 2) == percent;

    public static FeeBreakdown Calculate(IEnumerable<long> courseFees, decimal discountPercent)
    {
        if (!IsValidDiscountPercent(discountPercent))
        {
            throw new ArgumentOutOfRangeException(nameof(discountPercent),
                "Discount must be between 0 and 100 with at most two decimal places.");
        }

        long totalFee = 0;
        foreach (var fee in courseFees)
        {
            if (fee < 0) throw new ArgumentOutOfRangeException(nameof(courseFees), "Fee cannot be negative.");
            totalFee = checked(totalFee + fee);
        }

        // Half-up rounding to whole taka. All values are non-negative, so AwayFromZero == half-up.
        var rawDiscount = totalFee * discountPercent / 100m;
        var discount = (long)decimal.Round(rawDiscount, 0, MidpointRounding.AwayFromZero);

        return new FeeBreakdown(totalFee, discount, totalFee - discount);
    }
}

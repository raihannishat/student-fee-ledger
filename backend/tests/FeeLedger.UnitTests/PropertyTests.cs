using System.Numerics;
using FeeLedger.Api.Domain;
using FsCheck;
using FsCheck.Xunit;

namespace FeeLedger.UnitTests;

/// <summary>
/// Rules checked against thousands of generated inputs instead of a few hand-picked examples.
/// </summary>
public class PropertyTests
{
    // Course fees 0..1,000,000 taka, 1..10 courses; discount 0.00..100.00 % in basis points.
    private static Arbitrary<long[]> Fees() =>
        Gen.Choose(0, 1_000_000).Select(f => (long)f).ArrayOf().Where(a => a.Length is > 0 and <= 10).ToArbitrary();

    private static Arbitrary<int> BasisPoints() => Gen.Choose(0, 10_000).ToArbitrary();

    [Property(MaxTest = 5000)]
    public Property Discount_is_exact_half_up_rounding_of_the_total() =>
        Prop.ForAll(Fees(), BasisPoints(), (fees, bp) =>
        {
            var result = FeeCalculator.Calculate(fees, bp / 100m);
            var total = fees.Sum();

            // Reference in exact integer arithmetic: floor((total * bp + 5000) / 10000).
            var expected = (long)((new BigInteger(total) * bp + 5000) / 10000);

            return (result.TotalFee == total)
                .And(result.Discount == expected)
                .And(result.Payable == total - expected);
        });

    [Property(MaxTest = 5000)]
    public Property Discount_never_exceeds_the_fee_and_payable_is_never_negative() =>
        Prop.ForAll(Fees(), BasisPoints(), (fees, bp) =>
        {
            var r = FeeCalculator.Calculate(fees, bp / 100m);
            return (r.Discount >= 0).And(r.Discount <= r.TotalFee).And(r.Payable >= 0);
        });

    [Property(MaxTest = 2000)]
    public Property A_bigger_discount_never_makes_the_payable_bigger() =>
        Prop.ForAll(Fees(), BasisPoints(), BasisPoints(), (fees, a, b) =>
        {
            var (low, high) = a <= b ? (a, b) : (b, a);
            return FeeCalculator.Calculate(fees, high / 100m).Payable <= FeeCalculator.Calculate(fees, low / 100m).Payable;
        });

    [Property(MaxTest = 2000)]
    public Property Receipt_numbers_round_trip_and_are_always_ten_digits() =>
        Prop.ForAll(Gen.Choose(101, 999).ToArbitrary(), Gen.Choose(1, 9_999_999).ToArbitrary(), (code, seq) =>
        {
            var receipt = ReceiptNumber.Format(code, seq);
            return (receipt.Length == 10).And(ReceiptNumber.Parse(receipt) == (code, (long)seq));
        });

    [Property(MaxTest = 5000)]
    public Property Business_date_is_the_utc_plus_6_calendar_date() =>
        Prop.ForAll(Gen.Choose(0, int.MaxValue).ToArbitrary(), seconds =>
        {
            var instant = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000L + seconds);
            return DhakaTime.ToBusinessDate(instant) == DateOnly.FromDateTime(instant.UtcDateTime.AddHours(6));
        });

    [Property(MaxTest = 2000)]
    public Property Uuid7_keeps_its_timestamp_and_sorts_by_it() =>
        Prop.ForAll(Gen.Choose(0, int.MaxValue).ToArbitrary(), Gen.Choose(1, 100_000).ToArbitrary(), (offset, gap) =>
        {
            var t1 = DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000L + offset);
            var t2 = t1.AddMilliseconds(gap);
            var a = Uuid7.NewGuid(t1);
            var b = Uuid7.NewGuid(t2);
            return (Uuid7.GetTimestamp(a) == t1).And(string.CompareOrdinal(a.ToString(), b.ToString()) < 0);
        });
}

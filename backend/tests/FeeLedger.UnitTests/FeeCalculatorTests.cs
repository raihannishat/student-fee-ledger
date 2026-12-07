using FeeLedger.Api.Domain;
using FluentAssertions;

namespace FeeLedger.UnitTests;

public class FeeCalculatorTests
{
    [Theory]
    [InlineData(new long[] { 875 }, "10", 875, 88, 787)]          // 87.5 rounds up
    [InlineData(new long[] { 5000, 7000, 3000 }, "15", 15000, 2250, 12750)]
    [InlineData(new long[] { 1001 }, "12.5", 1001, 125, 876)]     // 125.125 rounds down
    [InlineData(new long[] { 999 }, "33.33", 999, 333, 666)]      // 332.9667 rounds up
    [InlineData(new long[] { 3 }, "50", 3, 2, 1)]                 // 1.5 rounds up
    [InlineData(new long[] { 5000 }, "0", 5000, 0, 5000)]
    [InlineData(new long[] { 5000 }, "100", 5000, 5000, 0)]
    [InlineData(new long[] { 0, 0 }, "20", 0, 0, 0)]
    public void Calculates_total_discount_and_payable(long[] fees, string percent, long total, long discount, long payable)
    {
        var result = FeeCalculator.Calculate(fees, decimal.Parse(percent));

        result.Should().Be(new FeeBreakdown(total, discount, payable));
    }

    [Fact]
    public void Discount_is_applied_to_the_total_not_per_course()
    {
        // Rounded once on the total (0.9 -> 1), not per course (0 + 0 + 0).
        FeeCalculator.Calculate([1, 1, 1], 30m).Discount.Should().Be(1);
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("100.01")]
    [InlineData("12.345")]
    public void Rejects_invalid_discount(string percent)
    {
        FeeCalculator.IsValidDiscountPercent(decimal.Parse(percent)).Should().BeFalse();
        var act = () => FeeCalculator.Calculate([1000], decimal.Parse(percent));
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Accepts_trailing_zero_scale()
    {
        FeeCalculator.IsValidDiscountPercent(12.50m).Should().BeTrue();
        FeeCalculator.IsValidDiscountPercent(12.500m).Should().BeTrue();
    }
}

using FeeLedger.Api.Domain;
using FluentAssertions;

namespace FeeLedger.UnitTests;

public class DhakaTimeTests
{
    [Theory]
    [InlineData("2026-12-07T17:59:59Z", "2026-12-07")] // 23:59:59 in Dhaka
    [InlineData("2026-12-07T18:00:00Z", "2026-12-08")] // midnight in Dhaka
    [InlineData("2026-12-06T18:00:00Z", "2026-12-07")]
    [InlineData("2026-12-07T23:30:00-05:00", "2026-12-08")] // offset of the input does not matter
    public void Business_date_follows_Dhaka_midnight(string instant, string expected)
    {
        DhakaTime.ToBusinessDate(DateTimeOffset.Parse(instant)).Should().Be(DateOnly.Parse(expected));
    }

    [Fact]
    public void Start_of_day_is_18_00_utc_on_the_previous_day()
    {
        DhakaTime.StartOfDayUtc(new DateOnly(2026, 12, 8))
            .Should().Be(new DateTimeOffset(2026, 12, 7, 18, 0, 0, TimeSpan.Zero));
    }
}

public class ReceiptNumberTests
{
    [Theory]
    [InlineData(101, 1, "1010000001")]
    [InlineData(999, 9_999_999, "9999999999")]
    [InlineData(250, 42, "2500000042")]
    public void Formats_ten_digits(int code, long seq, string expected)
    {
        ReceiptNumber.Format(code, seq).Should().Be(expected).And.HaveLength(10);
        ReceiptNumber.Parse(expected).Should().Be((code, seq));
    }

    [Theory]
    [InlineData(100, 1)]
    [InlineData(1000, 1)]
    [InlineData(101, 0)]
    [InlineData(101, 10_000_000)]
    public void Rejects_out_of_range(int code, long seq)
    {
        var act = () => ReceiptNumber.Format(code, seq);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}

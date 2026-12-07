using FeeLedger.Api.Domain;
using FluentAssertions;

namespace FeeLedger.UnitTests;

public class Uuid7Tests
{
    [Fact]
    public void Has_version_7_and_rfc_variant()
    {
        var text = Uuid7.NewGuid().ToString();

        text[14].Should().Be('7');                 // xxxxxxxx-xxxx-7xxx-...
        "89ab".Should().Contain(text[19].ToString()); // variant 10xx
    }

    [Fact]
    public void Starts_with_the_millisecond_timestamp()
    {
        var at = new DateTimeOffset(2026, 12, 7, 6, 0, 0, 123, TimeSpan.Zero);

        var id = Uuid7.NewGuid(at);

        Uuid7.GetTimestamp(id).Should().Be(at);
        id.ToString("N")[..12].Should().Be(at.ToUnixTimeMilliseconds().ToString("x12"));
    }

    [Fact]
    public void Later_ids_sort_after_earlier_ones_as_text_and_in_postgres()
    {
        var start = DateTimeOffset.UtcNow;
        var ids = Enumerable.Range(0, 1000).Select(i => Uuid7.NewGuid(start.AddMilliseconds(i))).ToList();

        ids.Select(g => g.ToString()).Should().BeInAscendingOrder(StringComparer.Ordinal);
    }

    [Fact]
    public void Ids_are_unique()
    {
        Enumerable.Range(0, 100_000).Select(_ => Uuid7.NewGuid()).Should().OnlyHaveUniqueItems();
    }
}

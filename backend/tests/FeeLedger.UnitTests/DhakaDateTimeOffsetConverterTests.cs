using System.Text.Json;
using FeeLedger.Api.Infrastructure;
using FluentAssertions;

namespace FeeLedger.UnitTests;

public class DhakaDateTimeOffsetConverterTests
{
    private record Body([property: System.Text.Json.Serialization.JsonConverter(typeof(DhakaDateTimeOffsetConverter))] DateTimeOffset? At);

    private static DateTimeOffset? Read(string json) =>
        JsonSerializer.Deserialize<Body>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.At;

    [Theory]
    [InlineData("2026-12-07T10:30:00", "2026-12-07T04:30:00Z")]       // no offset: Bangladesh time
    [InlineData("2026-12-07T10:30:00+06:00", "2026-12-07T04:30:00Z")]
    [InlineData("2026-12-07T04:30:00Z", "2026-12-07T04:30:00Z")]
    [InlineData("2026-12-06T23:30:00-05:00", "2026-12-07T04:30:00Z")]
    public void Reads_the_same_instant_whatever_the_server_time_zone(string input, string expectedUtc)
    {
        Read($"{{\"at\":\"{input}\"}}")!.Value.UtcDateTime.Should().Be(DateTimeOffset.Parse(expectedUtc).UtcDateTime);
    }

    [Fact]
    public void Null_and_missing_are_null() => (Read("{\"at\":null}"), Read("{}")).Should().Be((null, null));

    [Fact]
    public void Garbage_is_rejected()
    {
        var act = () => Read("{\"at\":\"yesterday\"}");
        act.Should().Throw<JsonException>();
    }
}

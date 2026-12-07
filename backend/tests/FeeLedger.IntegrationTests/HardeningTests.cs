using FeeLedger.IntegrationTests.Infrastructure;
using FluentAssertions;

namespace FeeLedger.IntegrationTests;

public class HardeningTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task Every_response_carries_a_request_id_and_errors_include_it()
    {
        using var ok = await api.Client.GetAsync("/branches");
        ok.Headers.GetValues("X-Request-Id").Single().Should().NotBeNullOrWhiteSpace();

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/students/{Guid.Empty}");
        request.Headers.Add("X-Request-Id", "counter-3-abc123");
        using var notFound = await api.Client.SendAsync(request);
        var body = System.Text.Json.Nodes.JsonNode.Parse(await notFound.Content.ReadAsStringAsync());

        notFound.Headers.GetValues("X-Request-Id").Single().Should().Be("counter-3-abc123");
        body!["requestId"]!.GetValue<string>().Should().Be("counter-3-abc123");
    }

    [Fact]
    public async Task Unsafe_request_ids_are_replaced()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/branches");
        request.Headers.TryAddWithoutValidation("X-Request-Id", "<script>alert(1)</script>");
        using var response = await api.Client.SendAsync(request);

        response.Headers.GetValues("X-Request-Id").Single().Should().NotContain("<");
    }

    [Fact]
    public async Task Security_headers_are_set()
    {
        using var response = await api.Client.GetAsync("/branches");

        response.Headers.GetValues("X-Content-Type-Options").Single().Should().Be("nosniff");
        response.Headers.GetValues("X-Frame-Options").Single().Should().Be("DENY");
        response.Headers.GetValues("Referrer-Policy").Single().Should().Be("no-referrer");
        response.Headers.GetValues("Content-Security-Policy").Single().Should().Contain("frame-ancestors 'none'");
    }

    [Fact]
    public async Task Writes_are_rate_limited_per_client_but_reads_are_not()
    {
        var limited = api.CreateClient(settings: new Dictionary<string, string> { ["RateLimiting:WritesPerMinute"] = "3" });

        var statuses = new List<int>();
        for (var i = 0; i < 4; i++)
            statuses.Add((await limited.PostJsonAsync("/branches", new { name = $"Rate {Guid.NewGuid():N}" })).Status);

        statuses.Should().Equal(201, 201, 201, 429);
        var (status, body) = await limited.PostJsonAsync("/branches", new { name = "one more" });
        status.Should().Be(429);
        body!["code"]!.GetValue<string>().Should().Be("RATE_LIMITED");

        for (var i = 0; i < 10; i++) (await limited.GetJsonAsync("/branches")).Status.Should().Be(200);
    }

    [Fact]
    public async Task Liveness_and_readiness()
    {
        (await api.Client.GetJsonAsync("/health/live")).Status.Should().Be(200);
        var (status, ready) = await api.Client.GetJsonAsync("/health/ready");
        status.Should().Be(200);
        ready!["database"]!.GetValue<bool>().Should().BeTrue();
    }
}

/// <summary>Seeding needs an empty database, so it has its own fixture.</summary>
public class DemoSeedTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task Demo_data_is_created_once_and_follows_the_ledger_rules()
    {
        var seeded = api.CreateClient(settings: new Dictionary<string, string> { ["Seed:DemoData"] = "true" });
        api.CreateClient(settings: new Dictionary<string, string> { ["Seed:DemoData"] = "true" }); // second instance: no-op

        var (_, branches) = await seeded.GetJsonAsync("/branches");
        branches!.AsArray().Should().HaveCount(2);
        var (_, students) = await seeded.GetJsonAsync("/students");
        students.Long("total").Should().Be(5);
        var (_, audit) = await seeded.GetJsonAsync("/receipts/audit");
        audit!["allOk"]!.GetValue<bool>().Should().BeTrue();
    }
}

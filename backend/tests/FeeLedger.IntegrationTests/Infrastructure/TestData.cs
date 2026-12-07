using System.Text.Json.Nodes;
using FeeLedger.Api.Domain;
using FluentAssertions;

namespace FeeLedger.IntegrationTests.Infrastructure;

public record TestBranch(string Id, int Code);
public record TestProgram(string Id, string[] CourseIds);

public static class TestData
{
    private static int _mobileCounter = Random.Shared.Next(10_000_000, 90_000_000);

    public static string NewMobile() => $"017{Interlocked.Increment(ref _mobileCounter):D8}";

    public static async Task<TestBranch> CreateBranch(this HttpClient client)
    {
        var (status, body) = await client.PostJsonAsync("/branches", new { name = $"Branch {Uuid7.NewGuid():N}" });
        status.Should().Be(201);
        return new TestBranch(body!["id"]!.GetValue<string>(), body["code"]!.GetValue<int>());
    }

    public static async Task<TestProgram> CreateProgram(this HttpClient client, params long[] fees)
    {
        var (status, body) = await client.PostJsonAsync("/programs", new
        {
            name = $"Program {Uuid7.NewGuid():N}",
            courses = fees.Select((fee, i) => new { name = $"Course {i + 1}", fee }).ToArray()
        });
        status.Should().Be(201);
        // Courses come back sorted by name: "Course 1", "Course 2", ...
        var ids = body!["courses"]!.AsArray().Select(c => c!["id"]!.GetValue<string>()).ToArray();
        return new TestProgram(body["id"]!.GetValue<string>(), ids);
    }

    public static async Task<JsonNode> Enroll(this HttpClient client, TestBranch branch, TestProgram program,
        decimal discountPercent = 0, string[]? courseIds = null)
    {
        var (status, body) = await client.PostJsonAsync("/students", new
        {
            name = "Test Student",
            mobile = NewMobile(),
            branchId = branch.Id,
            programId = program.Id,
            courseIds = courseIds ?? program.CourseIds,
            discountPercent
        });
        status.Should().Be(201, body?.ToJsonString());
        return body!;
    }

    public static Task<(int Status, JsonNode? Body)> Pay(this HttpClient client, string studentId, TestBranch branch,
        long amount, string? key = null, DateTimeOffset? receivedAt = null) =>
        client.PostJsonAsync($"/students/{studentId}/payments",
            new { branchId = branch.Id, amount, receivedAt },
            new Dictionary<string, string> { ["Idempotency-Key"] = key ?? Uuid7.NewGuid().ToString() });

    public static Task<(int Status, JsonNode? Body)> Reverse(this HttpClient client, string paymentId,
        string reason = "Wrong amount", string? key = null) =>
        client.PostJsonAsync($"/payments/{paymentId}/reversal", new { reason },
            new Dictionary<string, string> { ["Idempotency-Key"] = key ?? Uuid7.NewGuid().ToString() });

    public static string Id(this JsonNode? node) => node!["id"]!.GetValue<string>();
    public static long Long(this JsonNode? node, string name) => node![name]!.GetValue<long>();
}

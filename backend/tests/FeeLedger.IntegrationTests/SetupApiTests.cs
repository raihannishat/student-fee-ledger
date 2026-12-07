using FeeLedger.Api.Domain;
using FeeLedger.IntegrationTests.Infrastructure;
using FluentAssertions;

namespace FeeLedger.IntegrationTests;

public class SetupApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Fact]
    public async Task Branch_codes_are_assigned_in_order_and_names_are_unique()
    {
        var name = $"Branch {Uuid7.NewGuid():N}";
        var (status, first) = await api.Client.PostJsonAsync("/branches", new { name });
        status.Should().Be(201);
        var code = first!["code"]!.GetValue<int>();
        code.Should().BeInRange(101, 999);

        var (dupStatus, dup) = await api.Client.PostJsonAsync("/branches", new { name = name.ToLowerInvariant() });
        dupStatus.Should().Be(409);
        dup!["code"]!.GetValue<string>().Should().Be("BRANCH_NAME_TAKEN");

        var (_, second) = await api.Client.PostJsonAsync("/branches", new { name = name + " 2" });
        second!["code"]!.GetValue<int>().Should().Be(code + 1);
    }

    [Fact]
    public async Task Concurrent_branch_creation_never_reuses_a_code()
    {
        var prefix = Uuid7.NewGuid().ToString("N")[..8];
        var results = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(i => api.CreateClient().PostJsonAsync("/branches", new { name = $"{prefix}-{i}" })));

        results.Should().OnlyContain(r => r.Status == 201);
        results.Select(r => r.Body!["code"]!.GetValue<int>()).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Program_is_created_with_courses_and_fee_can_change()
    {
        var (status, program) = await api.Client.PostJsonAsync("/programs", new
        {
            name = $"Web Development {Uuid7.NewGuid():N}",
            courses = new[] { new { name = "Frontend", fee = 5000 }, new { name = "Backend", fee = 7000 } }
        });
        status.Should().Be(201);
        var courseId = program!["courses"]![0]!["id"]!.GetValue<string>();

        var (patchStatus, course) = await api.Client.SendJsonAsync(HttpMethod.Patch, $"/courses/{courseId}", new { fee = 7500 });
        patchStatus.Should().Be(200);
        course!["fee"]!.GetValue<long>().Should().Be(7500);
    }

    [Theory]
    [InlineData("{\"name\":\"P\",\"courses\":[]}", "courses")]
    [InlineData("{\"name\":\"\",\"courses\":[{\"name\":\"A\",\"fee\":1}]}", "name")]
    [InlineData("{\"name\":\"P\",\"courses\":[{\"name\":\"A\",\"fee\":-5}]}", "courses[0].fee")]
    [InlineData("{\"name\":\"P\",\"courses\":[{\"name\":\"A\",\"fee\":1},{\"name\":\"a\",\"fee\":1}]}", "courses[1].name")]
    [InlineData("{\"name\":\"P\",\"courses\":[{\"name\":\"A\",\"fee\":12.5}]}", "courses[0].fee")]
    public async Task Invalid_program_is_rejected_with_field_errors(string json, string field)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var response = await api.Client.PostAsync("/programs", content);
        var body = System.Text.Json.Nodes.JsonNode.Parse(await response.Content.ReadAsStringAsync());

        ((int)response.StatusCode).Should().Be(400);
        body!["code"]!.GetValue<string>().Should().Be("VALIDATION_FAILED");
        body["errors"]!.AsObject().Should().ContainKey(field);
    }
}

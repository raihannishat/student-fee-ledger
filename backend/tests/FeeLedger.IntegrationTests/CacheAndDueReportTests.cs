using FeeLedger.Api.Domain;
using FeeLedger.IntegrationTests.Infrastructure;
using FluentAssertions;
using StackExchange.Redis;

namespace FeeLedger.IntegrationTests;

public class CacheAndDueReportTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private HttpClient Client => api.Client;

    [Fact]
    public async Task Cached_program_list_reflects_fee_changes_and_new_programs()
    {
        var program = await Client.CreateProgram(1000);
        (await Client.GetJsonAsync("/programs")).Status.Should().Be(200); // fills the cache

        await Client.SendJsonAsync(HttpMethod.Patch, $"/courses/{program.CourseIds[0]}", new { fee = 1500 });
        var other = await Client.CreateProgram(2000);

        var (_, programs) = await Client.GetJsonAsync("/programs");
        var list = programs!.AsArray();
        list.Single(p => p!["id"]!.GetValue<string>() == program.Id)!["courses"]![0]!["fee"]!.GetValue<long>()
            .Should().Be(1500);
        list.Should().Contain(p => p!["id"]!.GetValue<string>() == other.Id);
    }

    [Fact]
    public async Task New_branch_appears_in_the_cached_branch_list()
    {
        (await Client.GetJsonAsync("/branches")).Status.Should().Be(200);
        var branch = await Client.CreateBranch();

        var (_, branches) = await Client.GetJsonAsync("/branches");
        branches!.AsArray().Should().Contain(b => b!["id"]!.GetValue<string>() == branch.Id);
    }

    [Fact]
    public async Task Only_closed_days_are_cached()
    {
        var branch = await Client.CreateBranch();
        var today = DhakaTime.ToBusinessDate(api.Clock.GetUtcNow());
        var yesterday = today.AddDays(-1);
        await Client.GetJsonAsync($"/branches/{branch.Id}/collections?date={today:yyyy-MM-dd}");
        await Client.GetJsonAsync($"/branches/{branch.Id}/collections?date={yesterday:yyyy-MM-dd}");

        await using var redis = await ConnectionMultiplexer.ConnectAsync(api.RedisConnection);
        var db = redis.GetDatabase();
        (await db.KeyExistsAsync($"{api.RedisKeyPrefix}:feeledger:collections:v1:{branch.Id}:{yesterday:yyyy-MM-dd}")).Should().BeTrue();
        (await db.KeyExistsAsync($"{api.RedisKeyPrefix}:feeledger:collections:v1:{branch.Id}:{today:yyyy-MM-dd}")).Should().BeFalse();
    }

    [Fact]
    public async Task Api_keeps_working_when_redis_is_down()
    {
        var noRedis = api.CreateClient(redisConnection: "127.0.0.1:1,connectTimeout=200");
        var branch = await noRedis.CreateBranch();
        var student = await noRedis.Enroll(branch, await noRedis.CreateProgram(1000));

        (await noRedis.GetJsonAsync("/programs")).Status.Should().Be(200);
        (await noRedis.Pay(student.Id(), branch, 400)).Status.Should().Be(201);
        var (_, health) = await noRedis.GetJsonAsync("/health");
        health!["redis"]!.GetValue<bool>().Should().BeFalse();
    }

    [Fact]
    public async Task Due_report_groups_dues_of_the_branch_students_by_program()
    {
        var home = await Client.CreateBranch();
        var elsewhere = await Client.CreateBranch();
        var web = await Client.CreateProgram(10_000);
        var data = await Client.CreateProgram(4_000);

        var s1 = await Client.Enroll(home, web);
        var s2 = await Client.Enroll(home, web, discountPercent: 50);
        var s3 = await Client.Enroll(home, data);
        await Client.Enroll(elsewhere, web);

        await Client.Pay(s1.Id(), home, 3_000);
        await Client.Pay(s2.Id(), elsewhere, 5_000); // paid elsewhere, still a home-branch student
        await Client.Pay(s3.Id(), home, 1_000);

        var (status, report) = await Client.GetJsonAsync($"/branches/{home.Id}/dues");

        status.Should().Be(200);
        report.Long("totalPayable").Should().Be(10_000 + 5_000 + 4_000);
        report.Long("totalPaid").Should().Be(9_000);
        report.Long("totalDue").Should().Be(10_000);
        var byProgram = report!["programs"]!.AsArray().ToDictionary(p => p!["programId"]!.GetValue<string>());
        byProgram[web.Id]!["studentCount"]!.GetValue<int>().Should().Be(2);
        byProgram[web.Id]!["studentsWithDue"]!.GetValue<int>().Should().Be(1);
        byProgram[web.Id]!.Long("totalDue").Should().Be(7_000);
        byProgram[data.Id]!.Long("totalDue").Should().Be(3_000);
    }
}

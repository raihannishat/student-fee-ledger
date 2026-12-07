using FeeLedger.Api.Domain;
using FeeLedger.IntegrationTests.Infrastructure;
using FluentAssertions;

namespace FeeLedger.IntegrationTests;

/// <summary>Moves the shared clock, so it has its own fixture (and database).</summary>
public class CollectionReportTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private HttpClient Client => api.Client;

    [Fact]
    public async Task Reversal_is_counted_on_its_own_day_at_the_original_branch_and_past_reports_never_change()
    {
        var home = await Client.CreateBranch();
        var counter = await Client.CreateBranch();
        var student = await Client.Enroll(home, await Client.CreateProgram(10_000));

        // Day 1: payment taken at the "counter" branch, late in the Dhaka evening.
        var day1 = DhakaTime.ToBusinessDate(api.Clock.GetUtcNow());
        api.Clock.SetUtcNow(DhakaTime.StartOfDayUtc(day1).AddHours(23).AddMinutes(50));
        var (_, paid) = await Client.Pay(student.Id(), counter, 2_500);
        await Client.Pay(student.Id(), counter, 1_000);
        var paymentId = paid!["payment"]!.Id();

        var (_, day1Before) = await Client.GetJsonAsync($"/branches/{counter.Id}/collections?date={day1:yyyy-MM-dd}");
        day1Before.Long("totalCollected").Should().Be(3_500);
        day1Before.Long("netCollection").Should().Be(3_500);

        // 20 minutes later it is already day 2 in Dhaka. Reverse while the home branch is selected in the UI.
        api.Clock.Advance(TimeSpan.FromMinutes(20));
        var day2 = day1.AddDays(1);
        var (status, _) = await Client.PostJsonAsync($"/payments/{paymentId}/reversal",
            new { reason = "Wrong amount", branchId = home.Id });
        status.Should().Be(201);

        var (_, day1After) = await Client.GetJsonAsync($"/branches/{counter.Id}/collections?date={day1:yyyy-MM-dd}");
        day1After!.ToJsonString().Should().Be(day1Before!.ToJsonString());

        var (_, day2Report) = await Client.GetJsonAsync($"/branches/{counter.Id}/collections?date={day2:yyyy-MM-dd}");
        day2Report.Long("totalCollected").Should().Be(0);
        day2Report.Long("totalReversed").Should().Be(2_500);
        day2Report.Long("netCollection").Should().Be(-2_500);
        day2Report!["reversals"]![0]!["paymentDate"]!.GetValue<string>().Should().Be(day1.ToString("yyyy-MM-dd"));

        var (_, homeDay2) = await Client.GetJsonAsync($"/branches/{home.Id}/collections?date={day2:yyyy-MM-dd}");
        homeDay2.Long("totalReversed").Should().Be(0);
    }

    [Theory]
    [InlineData("2026-13-01")]
    [InlineData("07-12-2026")]
    [InlineData("")]
    public async Task Invalid_date_is_rejected(string date)
    {
        var branch = await Client.CreateBranch();
        var (status, _) = await Client.GetJsonAsync($"/branches/{branch.Id}/collections?date={date}");
        status.Should().Be(400);
    }
}

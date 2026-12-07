using FeeLedger.IntegrationTests.Infrastructure;
using FluentAssertions;
using Npgsql;

namespace FeeLedger.IntegrationTests;

public class AuditAndReceiptTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private HttpClient Client => api.Client;

    [Fact]
    public async Task Receipt_has_everything_needed_to_print()
    {
        var branch = await Client.CreateBranch();
        var student = await Client.Enroll(branch, await Client.CreateProgram(5000), discountPercent: 10);
        var (_, paid) = await Client.Pay(student.Id(), branch, 1500);

        var (status, receipt) = await Client.GetJsonAsync($"/payments/{paid!["payment"]!.Id()}");

        status.Should().Be(200);
        receipt!["receiptNo"]!.GetValue<string>().Should().Be($"{branch.Code}0000001");
        receipt.Long("amount").Should().Be(1500);
        receipt["branchCode"]!.GetValue<int>().Should().Be(branch.Code);
        receipt["studentName"]!.GetValue<string>().Should().Be("Test Student");
        receipt.Long("due").Should().Be(4500 - 1500);
        receipt["reversal"].Should().BeNull();

        (await Client.GetJsonAsync($"/payments/{Guid.Empty}")).Status.Should().Be(404);
    }

    [Fact]
    public async Task Audit_confirms_gapless_receipts_and_reports_a_skipped_number()
    {
        var branch = await Client.CreateBranch();
        var student = await Client.Enroll(branch, await Client.CreateProgram(10_000));
        for (var i = 0; i < 3; i++) await Client.Pay(student.Id(), branch, 100);
        await Client.Pay(student.Id(), branch, 999_999); // rejected: must not leave a gap

        var mine = await AuditFor(branch);
        mine["ok"]!.GetValue<bool>().Should().BeTrue();
        mine.Long("receiptCount").Should().Be(3);
        mine["firstReceipt"]!.GetValue<string>().Should().Be($"{branch.Code}0000001");
        mine["lastReceipt"]!.GetValue<string>().Should().Be($"{branch.Code}0000003");

        // Simulate the fraud the brief describes: a number handed out with no payment recorded.
        await using (var conn = new NpgsqlConnection(api.ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(
                $"UPDATE branch_receipt_counters SET last_sequence = last_sequence + 1 WHERE branch_id = '{branch.Id}'", conn);
            await cmd.ExecuteNonQueryAsync();
        }
        await Client.Pay(student.Id(), branch, 100); // gets number 5; 4 is missing

        var after = await AuditFor(branch);
        after["ok"]!.GetValue<bool>().Should().BeFalse();
        after.Long("missingCount").Should().Be(1);
        after["missingReceipts"]!.AsArray().Select(x => x!.GetValue<string>())
            .Should().Equal($"{branch.Code}0000004");
    }

    private async Task<System.Text.Json.Nodes.JsonNode> AuditFor(TestBranch branch)
    {
        var (status, audit) = await Client.GetJsonAsync("/receipts/audit");
        status.Should().Be(200);
        return audit!["branches"]!.AsArray().Single(b => b!["branchId"]!.GetValue<string>() == branch.Id)!;
    }
}

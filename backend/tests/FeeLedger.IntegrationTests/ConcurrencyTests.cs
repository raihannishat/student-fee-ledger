using FeeLedger.Api.Domain;
using FeeLedger.IntegrationTests.Infrastructure;
using FluentAssertions;
using Npgsql;

namespace FeeLedger.IntegrationTests;

/// <summary>
/// Hammers the API from two independent app instances sharing one database,
/// the way several cashiers and several servers would in production.
/// </summary>
public class ConcurrencyTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private readonly HttpClient[] _instances = [api.Client, api.CreateClient()];

    private HttpClient Instance(int i) => _instances[i % _instances.Length];

    [Fact]
    public async Task Concurrent_payments_for_one_student_never_exceed_the_due()
    {
        var branch = await api.Client.CreateBranch();
        var student = await api.Client.Enroll(branch, await api.Client.CreateProgram(10_000));

        var results = await Task.WhenAll(Enumerable.Range(0, 50)
            .Select(i => Instance(i).Pay(student.Id(), branch, 500)));

        results.Count(r => r.Status == 201).Should().Be(20);
        results.Count(r => r.Status == 422).Should().Be(30);

        var (_, detail) = await api.Client.GetJsonAsync($"/students/{student.Id()}");
        detail.Long("totalPaid").Should().Be(10_000);
        detail.Long("due").Should().Be(0);
        await AssertLedgerConsistent();
    }

    [Fact]
    public async Task Receipt_numbers_stay_gapless_and_unique_under_load_with_failures()
    {
        var branch = await api.Client.CreateBranch();
        var program = await api.Client.CreateProgram(1_000);
        var students = new List<string>();
        for (var i = 0; i < 20; i++) students.Add((await api.Client.Enroll(branch, program)).Id());

        // 200 attempts on 20 students with 1,000 due each: 300 or 450 per attempt, so many attempts fail with 422.
        var results = await Task.WhenAll(Enumerable.Range(0, 200)
            .Select(i => Instance(i).Pay(students[i % students.Count], branch, i % 2 == 0 ? 300 : 450)));

        var succeeded = results.Where(r => r.Status == 201).ToList();
        results.Should().OnlyContain(r => r.Status == 201 || r.Status == 422);
        results.Should().Contain(r => r.Status == 422);

        var sequences = succeeded
            .Select(r => r.Body!["payment"]!["receiptNo"]!.GetValue<string>())
            .Select(no => { no.Should().StartWith(branch.Code.ToString()).And.HaveLength(10); return long.Parse(no[3..]); })
            .OrderBy(x => x)
            .ToList();
        sequences.Should().Equal(Enumerable.Range(1, succeeded.Count).Select(x => (long)x));

        await AssertLedgerConsistent();
    }

    [Fact]
    public async Task Branches_have_independent_receipt_sequences()
    {
        var a = await api.Client.CreateBranch();
        var b = await api.Client.CreateBranch();
        var student = await api.Client.Enroll(a, await api.Client.CreateProgram(100_000));

        var results = await Task.WhenAll(Enumerable.Range(0, 40)
            .Select(i => Instance(i).Pay(student.Id(), i % 2 == 0 ? a : b, 100)));

        var receipts = results.Select(r => r.Body!["payment"]!["receiptNo"]!.GetValue<string>()).ToList();
        receipts.Where(r => r.StartsWith(a.Code.ToString())).Select(r => long.Parse(r[3..])).Order()
            .Should().Equal(Enumerable.Range(1, 20).Select(x => (long)x));
        receipts.Where(r => r.StartsWith(b.Code.ToString())).Select(r => long.Parse(r[3..])).Order()
            .Should().Equal(Enumerable.Range(1, 20).Select(x => (long)x));
    }

    [Fact]
    public async Task Concurrent_reversals_of_one_payment_succeed_exactly_once()
    {
        var branch = await api.Client.CreateBranch();
        var student = await api.Client.Enroll(branch, await api.Client.CreateProgram(5_000));
        var (_, paid) = await api.Client.Pay(student.Id(), branch, 2_000);
        var paymentId = paid!["payment"]!.Id();

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Instance(i).Reverse(paymentId)));

        results.Count(r => r.Status == 201).Should().Be(1);
        results.Count(r => r.Status == 409).Should().Be(19);
        var (_, detail) = await api.Client.GetJsonAsync($"/students/{student.Id()}");
        detail.Long("due").Should().Be(5_000);
        await AssertLedgerConsistent();
    }

    [Fact]
    public async Task Payments_and_reversals_racing_on_one_student_keep_the_balance_right()
    {
        var branch = await api.Client.CreateBranch();
        var student = await api.Client.Enroll(branch, await api.Client.CreateProgram(3_000));
        var first = new List<string>();
        for (var i = 0; i < 3; i++) first.Add((await api.Client.Pay(student.Id(), branch, 1_000)).Body!["payment"]!.Id());

        // Due is 0. Reversals free up room that concurrent payments compete for.
        var reversals = first.Select((id, i) => Instance(i).Reverse(id));
        var payments = Enumerable.Range(0, 12).Select(i => Instance(i).Pay(student.Id(), branch, 1_000));
        await Task.WhenAll(reversals.Concat(payments));

        var (_, detail) = await api.Client.GetJsonAsync($"/students/{student.Id()}");
        detail.Long("totalPaid").Should().BeInRange(0, 3_000);
        await AssertLedgerConsistent();
    }

    [Fact]
    public async Task Double_submit_with_one_key_creates_one_payment()
    {
        var branch = await api.Client.CreateBranch();
        var student = await api.Client.Enroll(branch, await api.Client.CreateProgram(5_000));
        var key = Uuid7.NewGuid().ToString();

        var results = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(i => Instance(i).Pay(student.Id(), branch, 1_000, key)));

        results.Should().OnlyContain(r => r.Status == 201 || r.Status == 200);
        results.Count(r => r.Status == 201).Should().Be(1);
        results.Select(r => r.Body!["payment"]!["receiptNo"]!.GetValue<string>()).Distinct().Should().ContainSingle();
        var (_, detail) = await api.Client.GetJsonAsync($"/students/{student.Id()}");
        detail.Long("totalPaid").Should().Be(1_000);
    }

    /// <summary>For every student, the stored total equals payments minus reversals, and never exceeds payable.</summary>
    private async Task AssertLedgerConsistent()
    {
        await using var conn = new NpgsqlConnection(api.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("""
            SELECT count(*) FROM students s
            WHERE s.total_paid <> COALESCE((SELECT sum(p.amount) FROM payments p WHERE p.student_id = s.id), 0)
                               - COALESCE((SELECT sum(r.amount) FROM payment_reversals r
                                           JOIN payments p ON p.id = r.payment_id WHERE p.student_id = s.id), 0)
               OR s.total_paid > s.total_payable OR s.total_paid < 0
            """, conn);
        ((long)(await cmd.ExecuteScalarAsync())!).Should().Be(0);
    }
}

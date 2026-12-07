using FeeLedger.Api.Domain;
using FeeLedger.IntegrationTests.Infrastructure;
using FluentAssertions;
using Npgsql;

namespace FeeLedger.IntegrationTests;

/// <summary>The database itself refuses to change or delete ledger rows, even with direct SQL.</summary>
public class ImmutableLedgerTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    [Theory]
    [InlineData("UPDATE payments SET amount = amount + 1")]
    [InlineData("DELETE FROM payments")]
    [InlineData("TRUNCATE payments CASCADE")]
    [InlineData("UPDATE payment_reversals SET reason = 'edited'")]
    [InlineData("DELETE FROM payment_reversals")]
    public async Task Direct_sql_cannot_change_the_ledger(string sql)
    {
        var branch = await api.Client.CreateBranch();
        var student = await api.Client.Enroll(branch, await api.Client.CreateProgram(1000));
        var (_, paid) = await api.Client.Pay(student.Id(), branch, 500);
        await api.Client.Reverse(paid!["payment"]!.Id());

        await using var conn = new NpgsqlConnection(api.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        var act = () => cmd.ExecuteNonQueryAsync();

        (await act.Should().ThrowAsync<PostgresException>())
            .Which.MessageText.Should().Contain("cannot be changed or deleted");

        await using var count = new NpgsqlCommand("SELECT count(*) FROM payments", conn);
        ((long)(await count.ExecuteScalarAsync())!).Should().BeGreaterThan(0);
    }
}

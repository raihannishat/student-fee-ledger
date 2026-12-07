using FeeLedger.Api.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace FeeLedger.IntegrationTests.Infrastructure;

/// <summary>
/// Runs the real API against real PostgreSQL and Redis.
/// By default both are started with Testcontainers (Docker required). To use servers
/// you already have, set FEELEDGER_TEST_POSTGRES (an admin connection string) and FEELEDGER_TEST_REDIS.
/// Every fixture gets its own fresh database.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private readonly List<WebApplicationFactory<Program>> _instances = [];

    public string ConnectionString { get; private set; } = "";

    /// <summary>Shared by every API instance of this fixture, so tests can move time (e.g. to the next Dhaka day).</summary>
    public FakeTimeProvider Clock { get; } =
        new(FeeLedger.Api.Domain.DhakaTime.StartOfDayUtc(FeeLedger.Api.Domain.DhakaTime.ToBusinessDate(DateTimeOffset.UtcNow)).AddHours(12));
    private string _redisConnection = "";
    public string RedisConnection => _redisConnection;

    /// <summary>Each fixture has its own database, so it also gets its own cache namespace.</summary>
    public string RedisKeyPrefix { get; } = $"test-{Guid.NewGuid():N}";

    public async Task InitializeAsync()
    {
        var externalPg = Environment.GetEnvironmentVariable("FEELEDGER_TEST_POSTGRES");
        var externalRedis = Environment.GetEnvironmentVariable("FEELEDGER_TEST_REDIS");

        string adminConnection;
        if (string.IsNullOrWhiteSpace(externalPg))
        {
            _postgres = new PostgreSqlBuilder("postgres:16-alpine")
                .WithCommand("-c", "max_connections=300").Build();
            await _postgres.StartAsync();
            adminConnection = _postgres.GetConnectionString();
        }
        else
        {
            adminConnection = externalPg;
        }

        if (string.IsNullOrWhiteSpace(externalRedis))
        {
            _redis = new RedisBuilder("redis:7-alpine").Build();
            await _redis.StartAsync();
            _redisConnection = _redis.GetConnectionString();
        }
        else
        {
            _redisConnection = externalRedis;
        }

        ConnectionString = new NpgsqlConnectionStringBuilder(adminConnection)
        {
            Database = $"feeledger_test_{Uuid7.NewGuid():N}",
            MaxPoolSize = 200
        }.ConnectionString;

        // First instance applies migrations (and creates the database).
        _ = CreateClient();
    }

    /// <summary>Default client, backed by the first API instance.</summary>
    public HttpClient Client => _instances[0].CreateClient();

    /// <summary>
    /// Starts another, independent API instance on the same database, to simulate
    /// several app servers running side by side in production.
    /// </summary>
    public HttpClient CreateClient(string? redisConnection = null, IDictionary<string, string>? settings = null)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Postgres", ConnectionString);
            b.UseSetting("ConnectionStrings:Redis", (redisConnection ?? _redisConnection) + ",abortConnect=false");
            b.UseSetting("Redis:KeyPrefix", RedisKeyPrefix);
            foreach (var (key, value) in settings ?? new Dictionary<string, string>()) b.UseSetting(key, value);
            b.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
        });
        _instances.Add(factory);
        return factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        foreach (var instance in _instances) await instance.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
        else
        {
            var db = new NpgsqlConnectionStringBuilder(ConnectionString);
            var admin = new NpgsqlConnectionStringBuilder(ConnectionString) { Database = "postgres" };
            await using var conn = new NpgsqlConnection(admin.ConnectionString);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{db.Database}\" WITH (FORCE)", conn);
            await cmd.ExecuteNonQueryAsync();
        }
        if (_redis is not null) await _redis.DisposeAsync();
    }
}

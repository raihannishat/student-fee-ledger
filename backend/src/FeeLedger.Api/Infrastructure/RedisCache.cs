using System.Text.Json;
using StackExchange.Redis;

namespace FeeLedger.Api.Infrastructure;

public static class CacheKeys
{
    public const string Branches = "feeledger:branches:v1";
    public const string Programs = "feeledger:programs:v1";
    public static string Collections(Guid branchId, DateOnly date) => $"feeledger:collections:v1:{branchId}:{date:yyyy-MM-dd}";
}

/// <summary>
/// Read-through cache in Redis. Purely an optimisation: if Redis is down or slow the call falls back
/// to the database, and no correctness rule (due, receipts, locks) ever depends on it.
/// </summary>
public class RedisCache(IConnectionMultiplexer redis, IConfiguration config, ILogger<RedisCache> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Namespace for all keys, so several deployments (or test databases) can share one Redis safely.</summary>
    private readonly string _prefix = config["Redis:KeyPrefix"] is { Length: > 0 } p ? p + ":" : "";

    private RedisKey Key(string key) => _prefix + key;

    public async Task<T> GetOrCreateAsync<T>(string key, TimeSpan ttl, Func<Task<T>> factory)
    {
        var db = redis.GetDatabase();
        try
        {
            if (redis.IsConnected)
            {
                var cached = await db.StringGetAsync(Key(key));
                if (cached.HasValue) return JsonSerializer.Deserialize<T>(cached.ToString(), Json)!;
            }
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or JsonException)
        {
            logger.LogWarning(ex, "Cache read failed for {Key}; using the database", key);
        }

        var value = await factory();

        try
        {
            if (redis.IsConnected)
                await db.StringSetAsync(Key(key), JsonSerializer.Serialize(value, Json), ttl);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            logger.LogWarning(ex, "Cache write failed for {Key}", key);
        }

        return value;
    }

    public async Task InvalidateAsync(params string[] keys)
    {
        try
        {
            if (redis.IsConnected)
                await redis.GetDatabase().KeyDeleteAsync(keys.Select(Key).ToArray());
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            // Entries expire on their own (short TTL), so a missed delete self-heals.
            logger.LogWarning(ex, "Cache invalidation failed for {Keys}", string.Join(", ", keys));
        }
    }
}

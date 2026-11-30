using System.Text.Json;
using Microsoft.Extensions.Logging;
using MiddleCsharp.Events.Application.Abstractions.Caching;
using StackExchange.Redis;

namespace MiddleCsharp.Events.Infrastructure.Caching;

/// <summary>
/// Best-effort Redis cache. StackExchange.Redis has no CancellationToken overloads for
/// the commands used here, so tokens are checked before each call and an in-flight call
/// is bounded by the client's AsyncTimeout instead of by cancellation.
/// </summary>
internal sealed class RedisCache : ICacheService
{
    private static readonly JsonSerializerOptions SerializerOptions =
        new(JsonSerializerDefaults.Web);

    private readonly IConnectionMultiplexer _connection;
    private readonly ILogger<RedisCache> _logger;

    public RedisCache(IConnectionMultiplexer connection, ILogger<RedisCache> logger)
    {
        _connection = connection;
        _logger = logger;
    }

    public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var value = await _connection.GetDatabase().StringGetAsync(key);

            if (value.IsNullOrEmpty)
            {
                return default;
            }

            return JsonSerializer.Deserialize<T>(value.ToString(), SerializerOptions);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Cache is best-effort: Redis failures must not fail the request. The caller
            // treats a null result as a cache miss and reads the database instead.
            LogFailure(exception, "read", key);
            return default;
        }
    }

    public async Task SetAsync<T>(
        string key,
        T value,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var payload = JsonSerializer.Serialize(value, SerializerOptions);
            await _connection.GetDatabase().StringSetAsync(key, payload, ttl);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogFailure(exception, "write", key);
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await _connection.GetDatabase().KeyDeleteAsync(key);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            LogFailure(exception, "invalidation", key);
        }
    }

    private void LogFailure(Exception exception, string operation, string key)
    {
        // Connectivity problems are expected while Redis is down or slow. One compact line
        // is enough; a full stack trace per request would flood the log during an outage.
        if (exception is RedisConnectionException or RedisTimeoutException)
        {
            _logger.LogWarning(
                "Cache {Operation} failed for key {CacheKey}: {Reason}",
                operation,
                key,
                exception.Message);

            return;
        }

        _logger.LogWarning(exception, "Cache {Operation} failed for key {CacheKey}", operation, key);
    }
}

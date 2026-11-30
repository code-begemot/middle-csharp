using Microsoft.Extensions.Logging.Abstractions;
using MiddleCsharp.Events.Infrastructure.Caching;
using StackExchange.Redis;

namespace MiddleCsharp.IntegrationTests;

[Collection(RedisCollection.Name)]
public sealed class RedisCacheIntegrationTests
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(2);

    private readonly RedisCache _cache;
    private readonly IDatabase _database;

    public RedisCacheIntegrationTests(RedisFixture fixture)
    {
        _cache = new RedisCache(fixture.Connection, NullLogger<RedisCache>.Instance);
        _database = fixture.Connection.GetDatabase();
    }

    [Fact]
    public async Task SetAndGet_RoundTripsValue()
    {
        // Arrange
        var key = NewKey();
        var value = new CachedEvent(Guid.NewGuid(), "Cached event", 5);

        // Act
        await _cache.SetAsync(key, value, Ttl);
        var result = await _cache.GetAsync<CachedEvent>(key);

        // Assert
        Assert.Equal(value, result);
    }

    [Fact]
    public async Task Get_MissingKey_ReturnsDefault()
    {
        // Act
        var result = await _cache.GetAsync<CachedEvent>(NewKey());

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task Remove_DeletesKey()
    {
        // Arrange
        var key = NewKey();
        await _cache.SetAsync(key, new CachedEvent(Guid.NewGuid(), "Cached event", 5), Ttl);

        // Act
        await _cache.RemoveAsync(key);

        // Assert
        Assert.Null(await _cache.GetAsync<CachedEvent>(key));
    }

    [Fact]
    public async Task Set_AppliesTtl()
    {
        // Arrange
        var key = NewKey();

        // Act
        await _cache.SetAsync(key, new CachedEvent(Guid.NewGuid(), "Cached event", 5), Ttl);
        var remaining = await _database.KeyTimeToLiveAsync(key);

        // Assert
        Assert.NotNull(remaining);
        Assert.InRange(remaining.Value, TimeSpan.FromSeconds(1), Ttl);
    }

    [Fact]
    public async Task Keys_AreIsolated()
    {
        // Arrange
        var firstKey = NewKey();
        var secondKey = NewKey();
        await _cache.SetAsync(firstKey, new CachedEvent(Guid.NewGuid(), "First", 1), Ttl);
        await _cache.SetAsync(secondKey, new CachedEvent(Guid.NewGuid(), "Second", 2), Ttl);

        // Act
        var first = await _cache.GetAsync<CachedEvent>(firstKey);
        var second = await _cache.GetAsync<CachedEvent>(secondKey);

        // Assert
        Assert.Equal("First", first?.Title);
        Assert.Equal("Second", second?.Title);
    }

    [Fact]
    public async Task Get_WithCancelledToken_Throws()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        var exception = await Record.ExceptionAsync(
            () => _cache.GetAsync<CachedEvent>(NewKey(), cancellation.Token));

        // Assert
        Assert.IsType<OperationCanceledException>(exception);
    }

    private static string NewKey() => $"event:test:{Guid.NewGuid():N}";

    private sealed record CachedEvent(Guid Id, string Title, int AvailableSeats);
}

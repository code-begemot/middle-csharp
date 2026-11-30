using Microsoft.Extensions.Logging.Abstractions;
using MiddleCsharp.Events.Infrastructure.Caching;

namespace MiddleCsharp.Events.Tests.Caching;

public sealed class RedisCacheTests : IClassFixture<UnavailableRedisFixture>
{
    private readonly RedisCache _cache;

    public RedisCacheTests(UnavailableRedisFixture fixture)
    {
        _cache = new RedisCache(fixture.Connection, NullLogger<RedisCache>.Instance);
    }

    [Fact]
    public async Task GetAsync_RedisUnavailable_ReturnsDefaultInsteadOfThrowing()
    {
        // Act
        var result = await _cache.GetAsync<string>("event:unavailable");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task SetAsync_RedisUnavailable_DoesNotThrow()
    {
        // Act
        var exception = await Record.ExceptionAsync(
            () => _cache.SetAsync("event:unavailable", "value", TimeSpan.FromMinutes(1)));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task RemoveAsync_RedisUnavailable_DoesNotThrow()
    {
        // Act
        var exception = await Record.ExceptionAsync(
            () => _cache.RemoveAsync("event:unavailable"));

        // Assert
        Assert.Null(exception);
    }
}

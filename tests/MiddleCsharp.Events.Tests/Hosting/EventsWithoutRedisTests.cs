using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using MiddleCsharp.Events.Application.Abstractions.Caching;
using MiddleCsharp.Events.Application.DTOs;
using MiddleCsharp.Events.Infrastructure.Caching;

namespace MiddleCsharp.Events.Tests.Hosting;

public sealed class EventsWithoutRedisTests : IClassFixture<EventsWithoutRedisApplicationFactory>
{
    private readonly EventsWithoutRedisApplicationFactory _factory;
    private readonly HttpClient _client;

    public EventsWithoutRedisTests(EventsWithoutRedisApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public void CacheService_IsBackedByRedis()
    {
        // Assert: the test would be meaningless if the cache had been replaced by a stub.
        Assert.IsType<RedisCache>(_factory.Services.GetRequiredService<ICacheService>());
    }

    [Fact]
    public async Task GetTopEvents_WithoutRedis_ReturnsOkFromDatabase()
    {
        // Act
        var response = await _client.GetAsync("/events/top");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var items = await response.Content.ReadFromJsonAsync<List<EventResponse>>();
        Assert.NotNull(items);
        Assert.Empty(items);
    }

    [Fact]
    public async Task GetEventById_WithoutRedis_ReturnsNotFoundInsteadOfServerError()
    {
        // Act
        var response = await _client.GetAsync($"/events/{Guid.NewGuid()}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}

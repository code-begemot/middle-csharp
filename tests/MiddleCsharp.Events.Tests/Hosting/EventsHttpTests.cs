using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MiddleCsharp.Events.Application.DTOs;

namespace MiddleCsharp.Events.Tests.Hosting;

public sealed class EventsHttpTests : IClassFixture<EventsApplicationFactory>
{
    private readonly EventsApplicationFactory _factory;
    private readonly HttpClient _client;

    public EventsHttpTests(EventsApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetEvents_Anonymous_ReturnsOk()
    {
        // Act
        var response = await _client.GetAsync("/events");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GetTopEvents_Anonymous_ReturnsOkAndArray()
    {
        // Act
        var response = await _client.GetAsync("/events/top");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var items = await response.Content.ReadFromJsonAsync<List<EventResponse>>();
        Assert.NotNull(items);
        Assert.True(items.Count <= 10);
    }

    [Fact]
    public async Task CreateEvent_WithoutToken_Returns401ProblemDetails()
    {
        // Act
        var response = await CreateEventAsync(_client);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CreateEvent_WithUserToken_Returns403ProblemDetails()
    {
        // Arrange
        using var client = AuthorizedClient(TestJwt.Create(Guid.NewGuid(), "User"));

        // Act
        var response = await CreateEventAsync(client);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CreateEvent_WithAdminToken_ReturnsCreated()
    {
        // Arrange
        using var client = AuthorizedClient(TestJwt.Create(Guid.NewGuid(), "Admin"));

        // Act
        var response = await CreateEventAsync(client);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<EventResponse>();
        Assert.NotNull(created);
        Assert.Equal(5, created.TotalSeats);
        Assert.Equal(5, created.AvailableSeats);
        Assert.NotNull(response.Headers.Location);
    }

    [Fact]
    public async Task UpdateAndDelete_WithAdminToken_ReturnNoContent()
    {
        // Arrange
        using var client = AuthorizedClient(TestJwt.Create(Guid.NewGuid(), "Admin"));
        var created = await CreateEventAsync(client);
        var id = (await created.Content.ReadFromJsonAsync<EventResponse>())!.Id;

        // Act
        var update = await client.PutAsync($"/events/{id}", JsonContent.Create(new
        {
            title = "Updated",
            description = "Updated description",
            startAt = DateTime.UtcNow.AddDays(40),
            endAt = DateTime.UtcNow.AddDays(40).AddHours(1)
        }));

        var delete = await client.DeleteAsync($"/events/{id}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [Fact]
    public async Task GetUnknownEvent_Returns404ProblemDetails()
    {
        // Act
        var response = await _client.GetAsync($"/events/{Guid.NewGuid()}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task PatchEvents_Returns405()
    {
        // Act
        var response = await _client.PatchAsync("/events", content: null);

        // Assert
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task Swagger_ProtectsOnlyAdminOperations()
    {
        // Act
        var response = await _client.GetAsync("/swagger/v1/swagger.json");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.False(HasSecurity(document.RootElement, "/events", "get"));
        Assert.True(HasSecurity(document.RootElement, "/events", "post"));
    }

    private HttpClient AuthorizedClient(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static Task<HttpResponseMessage> CreateEventAsync(HttpClient client)
    {
        var start = DateTime.UtcNow.AddDays(30);

        return client.PostAsync("/events", JsonContent.Create(new
        {
            title = "HTTP test event",
            description = "Created by an HTTP test",
            startAt = start,
            endAt = start.AddHours(1),
            totalSeats = 5
        }));
    }

    [Fact]
    public async Task Metrics_AreExposedInPrometheusFormat()
    {
        // Arrange: one HTTP request so the server metrics contain a sample, and a
        // blocking collection so the runtime publishes the "last collection" gauges.
        await _client.GetAsync("/swagger/v1/swagger.json");
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

        // Act
        var response = await _client.GetAsync("/metrics");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("text/plain", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        // Every name below backs a Grafana dashboard query, so renaming an
        // instrument or dropping a label must fail this test.
        Assert.Contains("http_server_request_duration_seconds_count", body);
        Assert.Contains("http_server_request_duration_seconds_bucket", body);
        Assert.Contains("http_server_active_requests", body);
        Assert.Contains("http_response_status_code", body);
        Assert.Contains("dotnet_gc_last_collection_heap_size_bytes", body);
        Assert.Contains("dotnet_thread_pool_thread_count", body);
        Assert.True(
            HasMetricWithLabel(
                body,
                "http_server_request_duration_seconds_count",
                "service_name=\"events-service\""),
            "http_server_request_duration_seconds_count must carry the service_name label.");
    }

    private static bool HasMetricWithLabel(string body, string metricName, string label) =>
        body.Split('\n').Any(line =>
            line.StartsWith(metricName + "{", StringComparison.Ordinal) &&
            line.Contains(label, StringComparison.Ordinal));

    private static bool HasSecurity(JsonElement root, string path, string method) =>
        root.GetProperty("paths")
            .GetProperty(path)
            .GetProperty(method)
            .TryGetProperty("security", out var security) &&
        security.GetArrayLength() > 0;
}

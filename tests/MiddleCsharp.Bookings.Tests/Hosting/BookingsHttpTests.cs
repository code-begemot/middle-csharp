using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiddleCsharp.Bookings.Application.DTOs;
using MiddleCsharp.Bookings.Domain.Enums;

namespace MiddleCsharp.Bookings.Tests.Hosting;

public sealed class BookingsHttpTests : IClassFixture<BookingsApplicationFactory>
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };

    private readonly BookingsApplicationFactory _factory;
    private readonly HttpClient _client;

    public BookingsHttpTests(BookingsApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task BookWithoutToken_Returns401ProblemDetails()
    {
        var response = await _client.PostAsync($"/events/{Guid.NewGuid()}/book", content: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task BookWithEmptyEventId_Returns400ProblemDetails()
    {
        // Arrange
        using var client = AuthorizedClient(TestJwt.Create(Guid.NewGuid()));

        // Act
        var response = await client.PostAsync($"/events/{Guid.Empty}/book", content: null);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task BookWithUserToken_ReturnsAcceptedAndOwnerCanRead()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        using var client = AuthorizedClient(TestJwt.Create(userId));

        // Act
        var response = await client.PostAsync($"/events/{eventId}/book", content: null);

        // Assert
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.StartsWith("/bookings/", response.Headers.Location!.AbsolutePath);

        var booking = await response.Content.ReadFromJsonAsync<BookingInfo>(JsonOptions);
        Assert.NotNull(booking);
        Assert.Equal(eventId, booking.EventId);
        Assert.Equal(userId, booking.UserId);
        Assert.Equal(BookingStatus.Pending, booking.Status);

        var fetched = await client.GetAsync($"/bookings/{booking.Id}");
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
    }

    [Fact]
    public async Task GetForeignBooking_Returns403ProblemDetails()
    {
        // Arrange
        var bookingId = await CreateBookingAsync(Guid.NewGuid());
        using var otherClient = AuthorizedClient(TestJwt.Create(Guid.NewGuid()));

        // Act
        var response = await otherClient.GetAsync($"/bookings/{bookingId}");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task AdminCanReadForeignBooking()
    {
        // Arrange
        var bookingId = await CreateBookingAsync(Guid.NewGuid());
        using var adminClient = AuthorizedClient(TestJwt.Create(Guid.NewGuid(), "Admin"));

        // Act
        var response = await adminClient.GetAsync($"/bookings/{bookingId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CancelOwnPendingBooking_ReturnsNoContent()
    {
        // Arrange
        var userId = Guid.NewGuid();
        using var client = AuthorizedClient(TestJwt.Create(userId));
        var bookingId = await CreateBookingAsync(userId);

        // Act
        var response = await client.DeleteAsync($"/bookings/{bookingId}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var stored = await client.GetFromJsonAsync<BookingInfo>($"/bookings/{bookingId}", JsonOptions);
        Assert.NotNull(stored);
        Assert.Equal(BookingStatus.Cancelled, stored.Status);
        Assert.NotNull(stored.CancelledAt);
    }

    [Fact]
    public async Task GetUnknownBooking_Returns404ProblemDetails()
    {
        using var client = AuthorizedClient(TestJwt.Create(Guid.NewGuid()));

        var response = await client.GetAsync($"/bookings/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task MalformedToken_Returns401()
    {
        using var client = AuthorizedClient("not-a-valid-jwt");

        var response = await client.GetAsync($"/bookings/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Swagger_IsAvailable()
    {
        var response = await _client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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
                "service_name=\"bookings-service\""),
            "http_server_request_duration_seconds_count must carry the service_name label.");
    }

    private static bool HasMetricWithLabel(string body, string metricName, string label) =>
        body.Split('\n').Any(line =>
            line.StartsWith(metricName + "{", StringComparison.Ordinal) &&
            line.Contains(label, StringComparison.Ordinal));

    private HttpClient AuthorizedClient(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<Guid> CreateBookingAsync(Guid userId)
    {
        using var client = AuthorizedClient(TestJwt.Create(userId));
        var response = await client.PostAsync($"/events/{Guid.NewGuid()}/book", content: null);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var booking = await response.Content.ReadFromJsonAsync<BookingInfo>(JsonOptions);
        Assert.NotNull(booking);

        return booking.Id;
    }
}

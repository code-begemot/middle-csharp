using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiddleCsharp.Application.DTOs;
using MiddleCsharp.Domain.Enums;

namespace MiddleCsharp.Presentation.Tests.Hosting;

public sealed class CompositionRootTests : IClassFixture<PresentationApplicationFactory>
{
    private const string Password = "secret123";

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() }
        };

    private readonly PresentationApplicationFactory _factory;
    private readonly HttpClient _client;

    public CompositionRootTests(PresentationApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetEvents_ReturnsOkWithJson()
    {
        // Act
        var response = await _client.GetAsync("/events");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var page = await response.Content.ReadFromJsonAsync<PaginatedResult<EventResponse>>();
        Assert.NotNull(page);
    }

    [Fact]
    public async Task GetUnknownEvent_ReturnsProblemDetailsNotFound()
    {
        // Act
        var response = await _client.GetAsync($"/events/{Guid.NewGuid()}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CreateEvent_WithoutToken_Returns401ProblemDetails()
    {
        // Act
        var response = await CreateEventRequestAsync(_client);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CreateEvent_WithUserToken_Returns403ProblemDetails()
    {
        // Arrange
        var token = await RegisterAndLoginAsync(UserRole.User);
        using var client = AuthorizedClient(token);

        // Act
        var response = await CreateEventRequestAsync(client);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CreateEvent_WithAdminToken_ReturnsCreatedAndEventCanBeFetched()
    {
        // Arrange
        var token = await RegisterAndLoginAsync(UserRole.Admin);
        using var client = AuthorizedClient(token);

        // Act
        var created = await CreateEventAsync(client);

        // Assert
        var fetched = await _client.GetAsync($"/events/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);

        var stored = await fetched.Content.ReadFromJsonAsync<EventResponse>();
        Assert.NotNull(stored);
        Assert.Equal(created.Id, stored.Id);
    }

    [Fact]
    public async Task BookEvent_WithoutToken_Returns401ProblemDetails()
    {
        // Arrange
        var adminToken = await RegisterAndLoginAsync(UserRole.Admin);
        using var adminClient = AuthorizedClient(adminToken);
        var created = await CreateEventAsync(adminClient);

        // Act
        var response = await _client.PostAsync($"/events/{created.Id}/book", content: null);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task BookEvent_WithUserToken_ReturnsAcceptedAndOwnerCanRead()
    {
        // Arrange
        var adminToken = await RegisterAndLoginAsync(UserRole.Admin);
        using var adminClient = AuthorizedClient(adminToken);
        var created = await CreateEventAsync(adminClient);

        var userToken = await RegisterAndLoginAsync(UserRole.User);
        using var userClient = AuthorizedClient(userToken);

        // Act
        var response = await userClient.PostAsync($"/events/{created.Id}/book", content: null);

        // Assert
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var booking = await response.Content.ReadFromJsonAsync<BookingInfo>(JsonOptions);
        Assert.NotNull(booking);
        Assert.Equal(created.Id, booking.EventId);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.NotEqual(Guid.Empty, booking.UserId);
        Assert.NotNull(response.Headers.Location);

        var fetched = await userClient.GetAsync($"/bookings/{booking.Id}");
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
    }

    [Fact]
    public async Task GetBooking_OtherUser_Returns403ProblemDetails()
    {
        // Arrange
        var bookingId = await CreateBookingAsync();

        var otherToken = await RegisterAndLoginAsync(UserRole.User);
        using var otherClient = AuthorizedClient(otherToken);

        // Act
        var response = await otherClient.GetAsync($"/bookings/{bookingId}");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GetBooking_AdminCanReadForeignBooking()
    {
        // Arrange
        var bookingId = await CreateBookingAsync();

        var adminToken = await RegisterAndLoginAsync(UserRole.Admin);
        using var adminClient = AuthorizedClient(adminToken);

        // Act
        var response = await adminClient.GetAsync($"/bookings/{bookingId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CancelBooking_Owner_ReturnsNoContentAndReleasesSeat()
    {
        // Arrange
        var (_, userClient, eventId, bookingId) = await CreateBookingWithClientsAsync(totalSeats: 1);

        // Act
        var response = await userClient.DeleteAsync($"/bookings/{bookingId}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var stored = await userClient.GetFromJsonAsync<BookingInfo>($"/bookings/{bookingId}", JsonOptions);
        Assert.NotNull(stored);
        Assert.Equal(BookingStatus.Cancelled, stored.Status);

        var evt = await _client.GetFromJsonAsync<EventResponse>($"/events/{eventId}");
        Assert.NotNull(evt);
        Assert.Equal(1, evt.AvailableSeats);
    }

    [Fact]
    public async Task CancelBooking_OwnerTwice_Returns409ProblemDetails()
    {
        // Arrange
        var (_, userClient, _, bookingId) = await CreateBookingWithClientsAsync();
        await userClient.DeleteAsync($"/bookings/{bookingId}");

        // Act
        var response = await userClient.DeleteAsync($"/bookings/{bookingId}");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CancelBooking_OtherUser_Returns403ProblemDetails()
    {
        // Arrange
        var (_, _, _, bookingId) = await CreateBookingWithClientsAsync();

        var otherToken = await RegisterAndLoginAsync(UserRole.User);
        using var otherClient = AuthorizedClient(otherToken);

        // Act
        var response = await otherClient.DeleteAsync($"/bookings/{bookingId}");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CancelBooking_AdminCancelsForeignBooking()
    {
        // Arrange
        var (adminClient, _, _, bookingId) = await CreateBookingWithClientsAsync();

        // Act
        var response = await adminClient.DeleteAsync($"/bookings/{bookingId}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Login_WrongPasswordAndUnknownLogin_ReturnSameError()
    {
        // Arrange
        var login = $"user-{Guid.NewGuid():N}";
        var register = await _client.PostAsJsonAsync("/auth/register", new
        {
            login,
            password = Password
        });
        Assert.Equal(HttpStatusCode.NoContent, register.StatusCode);

        // Act
        var wrongPassword = await _client.PostAsJsonAsync("/auth/login", new
        {
            login,
            password = "wrong-password"
        });

        var unknownLogin = await _client.PostAsJsonAsync("/auth/login", new
        {
            login = $"unknown-{Guid.NewGuid():N}",
            password = Password
        });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknownLogin.StatusCode);

        var wrongProblem = await wrongPassword.Content.ReadFromJsonAsync<ProblemResponse>();
        var unknownProblem = await unknownLogin.Content.ReadFromJsonAsync<ProblemResponse>();

        Assert.NotNull(wrongProblem);
        Assert.NotNull(unknownProblem);
        Assert.Equal(wrongProblem.Detail, unknownProblem.Detail);
        Assert.Equal("Invalid login or password.", wrongProblem.Detail);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithMalformedToken_Returns401()
    {
        // Arrange
        using var client = AuthorizedClient("not-a-valid-jwt");

        // Act
        var response = await client.GetAsync($"/bookings/{Guid.NewGuid()}");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private async Task<string> RegisterAndLoginAsync(UserRole role)
    {
        var login = $"user-{Guid.NewGuid():N}";

        var register = await _client.PostAsJsonAsync("/auth/register", new
        {
            login,
            password = Password,
            role = role.ToString()
        });
        Assert.Equal(HttpStatusCode.NoContent, register.StatusCode);

        var loginResponse = await _client.PostAsJsonAsync("/auth/login", new
        {
            login,
            password = Password
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var token = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(token);
        Assert.False(string.IsNullOrWhiteSpace(token.AccessToken));

        return token.AccessToken;
    }

    private HttpClient AuthorizedClient(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<EventResponse> CreateEventAsync(HttpClient client, int totalSeats = 5)
    {
        var response = await CreateEventRequestAsync(client, totalSeats);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<EventResponse>();
        Assert.NotNull(created);

        return created;
    }

    private static Task<HttpResponseMessage> CreateEventRequestAsync(
        HttpClient client,
        int totalSeats = 5)
    {
        var startAt = DateTime.UtcNow.AddDays(30);

        return client.PostAsync("/events", JsonContent.Create(new
        {
            title = "Smoke event",
            description = "Composition root",
            startAt,
            endAt = startAt.AddHours(1),
            totalSeats
        }));
    }

    private async Task<Guid> CreateBookingAsync()
    {
        var (_, _, _, bookingId) = await CreateBookingWithClientsAsync();
        return bookingId;
    }

    private async Task<(HttpClient AdminClient, HttpClient UserClient, Guid EventId, Guid BookingId)>
        CreateBookingWithClientsAsync(int totalSeats = 5)
    {
        var adminToken = await RegisterAndLoginAsync(UserRole.Admin);
        var adminClient = AuthorizedClient(adminToken);
        var created = await CreateEventAsync(adminClient, totalSeats);

        var userToken = await RegisterAndLoginAsync(UserRole.User);
        var userClient = AuthorizedClient(userToken);

        var response = await userClient.PostAsync($"/events/{created.Id}/book", content: null);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var booking = await response.Content.ReadFromJsonAsync<BookingInfo>(JsonOptions);
        Assert.NotNull(booking);

        return (adminClient, userClient, created.Id, booking.Id);
    }

    private sealed class ProblemResponse
    {
        public string? Title { get; init; }
        public int Status { get; init; }
        public string? Detail { get; init; }
    }
}

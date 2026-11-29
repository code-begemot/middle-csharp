using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiddleCsharp.Application.DTOs;
using MiddleCsharp.Domain.Enums;

namespace MiddleCsharp.Presentation.Tests.Hosting;

public sealed class CompositionRootTests : IClassFixture<PresentationApplicationFactory>
{
    private const string Password = "secret123";
    private const string AdminLogin = "admin";
    private const string AdminPassword = "AdminSecret!2026";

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
        using var client = await CreateUserClientAsync();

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
        using var client = await CreateAdminClientAsync();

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
    public async Task UpdateEvent_WithoutToken_Returns401ProblemDetails()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
        var created = await CreateEventAsync(adminClient);

        // Act
        var response = await UpdateEventRequestAsync(_client, created.Id);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task UpdateEvent_WithUserToken_Returns403ProblemDetails()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
        var created = await CreateEventAsync(adminClient);
        using var userClient = await CreateUserClientAsync();

        // Act
        var response = await UpdateEventRequestAsync(userClient, created.Id);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task UpdateEvent_WithAdminToken_ReturnsNoContent()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
        var created = await CreateEventAsync(adminClient);

        // Act
        var response = await UpdateEventRequestAsync(adminClient, created.Id);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task DeleteEvent_WithUserToken_Returns403ProblemDetails()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
        var created = await CreateEventAsync(adminClient);
        using var userClient = await CreateUserClientAsync();

        // Act
        var response = await userClient.DeleteAsync($"/events/{created.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task DeleteEvent_WithAdminToken_ReturnsNoContent()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
        var created = await CreateEventAsync(adminClient);

        // Act
        var response = await adminClient.DeleteAsync($"/events/{created.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task BookEvent_WithoutToken_Returns401ProblemDetails()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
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
        using var adminClient = await CreateAdminClientAsync();
        var created = await CreateEventAsync(adminClient);
        using var userClient = await CreateUserClientAsync();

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
    public async Task BookPastEvent_Returns400ProblemDetails()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
        using var userClient = await CreateUserClientAsync();
        var past = await CreateEventAsync(
            adminClient,
            startAt: DateTime.UtcNow.AddDays(-1));

        // Act
        var response = await userClient.PostAsync($"/events/{past.Id}/book", content: null);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task BookPastEvent_WithOffsetAndUtcForms_Returns400ForBoth()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
        using var userClient = await CreateUserClientAsync();

        var instant = DateTimeOffset.UtcNow.AddHours(-1);
        var offset = TimeSpan.FromHours(3);

        var offsetStart = instant.ToOffset(offset)
            .ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        var utcStart = instant.UtcDateTime
            .ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "Z";
        var end = instant.AddHours(2).UtcDateTime
            .ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "Z";

        var offsetEvent = await CreateEventRawAsync(adminClient, offsetStart, end);
        var utcEvent = await CreateEventRawAsync(adminClient, utcStart, end);

        // Act
        var offsetBooking = await userClient.PostAsync($"/events/{offsetEvent.Id}/book", content: null);
        var utcBooking = await userClient.PostAsync($"/events/{utcEvent.Id}/book", content: null);

        // Assert
        Assert.Equal(offsetEvent.StartAt, utcEvent.StartAt);
        Assert.Equal(HttpStatusCode.BadRequest, offsetBooking.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, utcBooking.StatusCode);
    }

    [Fact]
    public async Task BookFutureEvent_WithOffset_ReturnsAccepted()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
        using var userClient = await CreateUserClientAsync();

        var instant = DateTimeOffset.UtcNow.AddHours(1);
        var offset = TimeSpan.FromHours(3);

        var start = instant.ToOffset(offset)
            .ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        var end = instant.AddHours(1).ToOffset(offset)
            .ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

        var created = await CreateEventRawAsync(adminClient, start, end);

        // Act
        var response = await userClient.PostAsync($"/events/{created.Id}/book", content: null);

        // Assert
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Fact]
    public async Task BookAboveActiveLimit_Returns409WithLimitInMessage()
    {
        // Arrange
        using var adminClient = await CreateAdminClientAsync();
        using var userClient = await CreateUserClientAsync();
        var created = await CreateEventAsync(adminClient, totalSeats: 20);

        for (var i = 0; i < 10; i++)
        {
            var accepted = await userClient.PostAsync($"/events/{created.Id}/book", content: null);
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        // Act
        var response = await userClient.PostAsync($"/events/{created.Id}/book", content: null);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.NotNull(problem);
        Assert.Contains("limit of 10", problem.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetBooking_OtherUser_Returns403ProblemDetails()
    {
        // Arrange
        var bookingId = await CreateBookingAsync();

        using var otherClient = await CreateUserClientAsync();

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

        using var adminClient = await CreateAdminClientAsync();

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
        Assert.NotNull(stored.CancelledAt);
        Assert.Null(stored.ProcessedAt);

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

        using var otherClient = await CreateUserClientAsync();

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
    public async Task Register_WithAdminRoleInBody_CreatesAdmin()
    {
        // Arrange
        var login = $"user-{Guid.NewGuid():N}";
        var register = await _client.PostAsJsonAsync("/auth/register", new
        {
            login,
            password = Password,
            role = nameof(UserRole.Admin)
        });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, register.StatusCode);

        var token = await LoginAsync(login, Password);
        using var client = AuthorizedClient(token);

        var response = await CreateEventRequestAsync(client);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Login_WrongPasswordAndUnknownLogin_ReturnSame400Error()
    {
        // Arrange
        var login = await RegisterUserAsync();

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
        Assert.Equal(
            "application/problem+json",
            wrongPassword.Content.Headers.ContentType?.MediaType);
        Assert.Equal(
            "application/problem+json",
            unknownLogin.Content.Headers.ContentType?.MediaType);

        var wrongProblem = await wrongPassword.Content.ReadFromJsonAsync<ProblemResponse>();
        var unknownProblem = await unknownLogin.Content.ReadFromJsonAsync<ProblemResponse>();

        Assert.NotNull(wrongProblem);
        Assert.NotNull(unknownProblem);
        Assert.Equal(wrongProblem.Detail, unknownProblem.Detail);
        Assert.Equal("Invalid login or password.", wrongProblem.Detail);
    }

    [Fact]
    public async Task Login_UppercaseLogin_ReturnsToken()
    {
        // Arrange
        var login = await RegisterUserAsync();

        // Act
        var response = await _client.PostAsJsonAsync("/auth/login", new
        {
            login = login.ToUpperInvariant(),
            password = Password
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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

    [Fact]
    public async Task Swagger_AnonymousOperations_HaveNoSecurityRequirement()
    {
        // Act
        var response = await _client.GetAsync("/swagger/v1/swagger.json");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.False(HasSecurity(document.RootElement, "/events", "get"));
        Assert.True(HasSecurity(document.RootElement, "/events", "post"));
        Assert.True(HasSecurity(document.RootElement, "/events/{id}/book", "post"));
        Assert.False(HasSecurity(document.RootElement, "/auth/login", "post"));
    }

    private static bool HasSecurity(JsonElement root, string path, string method) =>
        root.GetProperty("paths")
            .GetProperty(path)
            .GetProperty(method)
            .TryGetProperty("security", out var security) &&
        security.GetArrayLength() > 0;

    private async Task<string> RegisterUserAsync()
    {
        var login = $"user-{Guid.NewGuid():N}";

        var register = await _client.PostAsJsonAsync("/auth/register", new
        {
            login,
            password = Password
        });
        Assert.Equal(HttpStatusCode.NoContent, register.StatusCode);

        return login;
    }

    private async Task<string> LoginAsync(string login, string password)
    {
        var loginResponse = await _client.PostAsJsonAsync("/auth/login", new
        {
            login,
            password
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var token = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(token);
        Assert.False(string.IsNullOrWhiteSpace(token.AccessToken));

        return token.AccessToken;
    }

    private async Task<HttpClient> CreateUserClientAsync()
    {
        var login = await RegisterUserAsync();
        return AuthorizedClient(await LoginAsync(login, Password));
    }

    private async Task<HttpClient> CreateAdminClientAsync() =>
        AuthorizedClient(await LoginAsync(AdminLogin, AdminPassword));

    private HttpClient AuthorizedClient(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<EventResponse> CreateEventAsync(
        HttpClient client,
        int totalSeats = 5,
        DateTime? startAt = null)
    {
        var response = await CreateEventRequestAsync(client, totalSeats, startAt);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<EventResponse>();
        Assert.NotNull(created);

        return created;
    }

    private static Task<HttpResponseMessage> CreateEventRequestAsync(
        HttpClient client,
        int totalSeats = 5,
        DateTime? startAt = null)
    {
        var start = startAt ?? DateTime.UtcNow.AddDays(30);

        return client.PostAsync("/events", JsonContent.Create(new
        {
            title = "Smoke event",
            description = "Composition root",
            startAt = start,
            endAt = start.AddHours(1),
            totalSeats
        }));
    }

    private static async Task<EventResponse> CreateEventRawAsync(
        HttpClient client,
        string startAt,
        string endAt)
    {
        var json = $$"""
        {
            "title": "Timezone event",
            "description": "Raw date strings",
            "startAt": "{{startAt}}",
            "endAt": "{{endAt}}",
            "totalSeats": 5
        }
        """;

        var response = await client.PostAsync(
            "/events",
            new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<EventResponse>();
        Assert.NotNull(created);

        return created;
    }

    private static Task<HttpResponseMessage> UpdateEventRequestAsync(HttpClient client, Guid id)
    {
        var start = DateTime.UtcNow.AddDays(31);

        return client.PutAsync($"/events/{id}", JsonContent.Create(new
        {
            title = "Updated smoke event",
            description = "Composition root",
            startAt = start,
            endAt = start.AddHours(1)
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
        var adminClient = await CreateAdminClientAsync();
        var created = await CreateEventAsync(adminClient, totalSeats);

        var userClient = await CreateUserClientAsync();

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

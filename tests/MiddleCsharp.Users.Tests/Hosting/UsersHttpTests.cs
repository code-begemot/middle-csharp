using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using MiddleCsharp.Users.Application.DTOs;

namespace MiddleCsharp.Users.Tests.Hosting;

public sealed class UsersHttpTests : IClassFixture<UsersApplicationFactory>
{
    private const string Password = "secret123";

    private readonly HttpClient _client;

    public UsersHttpTests(UsersApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Register_NewUser_ReturnsNoContent()
    {
        var response = await _client.PostAsJsonAsync("/auth/register", new
        {
            login = $"user-{Guid.NewGuid():N}",
            password = Password
        });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Register_DuplicateLogin_ReturnsProblemDetailsBadRequest()
    {
        // Arrange
        var login = $"user-{Guid.NewGuid():N}";
        await _client.PostAsJsonAsync("/auth/register", new { login, password = Password });

        // Act
        var response = await _client.PostAsJsonAsync("/auth/register", new { login, password = Password });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Register_MissingPassword_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/auth/register", new
        {
            login = $"user-{Guid.NewGuid():N}"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Register_WithAdminRoleInBody_CreatesRegularUser()
    {
        // Arrange
        var login = $"user-{Guid.NewGuid():N}";

        // Act
        var register = await _client.PostAsJsonAsync("/auth/register", new
        {
            login,
            password = Password,
            role = "Admin"
        });
        var response = await _client.PostAsJsonAsync("/auth/login", new { login, password = Password });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, register.StatusCode);

        var token = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(token);

        var role = new JwtSecurityTokenHandler()
            .ReadJwtToken(token.AccessToken)
            .Claims
            .Single(claim => claim.Type == "role");

        Assert.Equal("User", role.Value);
    }

    [Fact]
    public async Task Login_ValidCredentials_ReturnsToken()
    {
        // Arrange
        var login = $"user-{Guid.NewGuid():N}";
        await _client.PostAsJsonAsync("/auth/register", new { login, password = Password });

        // Act
        var response = await _client.PostAsJsonAsync("/auth/login", new { login, password = Password });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var token = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(token);
        Assert.False(string.IsNullOrWhiteSpace(token.AccessToken));
        Assert.True(token.ExpiresAt > DateTime.UtcNow);
    }

    [Fact]
    public async Task Login_WrongPassword_ReturnsProblemDetailsBadRequest()
    {
        var login = $"user-{Guid.NewGuid():N}";
        await _client.PostAsJsonAsync("/auth/register", new { login, password = Password });

        var response = await _client.PostAsJsonAsync("/auth/login", new
        {
            login,
            password = "wrong-password"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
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
                "service_name=\"users-service\""),
            "http_server_request_duration_seconds_count must carry the service_name label.");
    }

    private static bool HasMetricWithLabel(string body, string metricName, string label) =>
        body.Split('\n').Any(line =>
            line.StartsWith(metricName + "{", StringComparison.Ordinal) &&
            line.Contains(label, StringComparison.Ordinal));
}

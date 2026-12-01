using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MiddleCsharp.Bookings.Presentation.Observability;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace MiddleCsharp.Bookings.Tests.Hosting;

public sealed class ObservabilityLoggingTests
{
    [Fact]
    public async Task RequestCompletion_IsWrittenToHostLogger()
    {
        // Arrange
        var sink = new CollectingSink();
        using var logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .Enrich.WithProperty("service_name", "bookings-service")
            .WriteTo.Sink(sink)
            .CreateLogger();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.AddServiceObservability("bookings-service");

        // AddServiceObservability registers its own Serilog logger. Replace it so
        // the test can observe request completion events without a console sink.
        builder.Host.ConfigureServices((_, services) =>
            services.AddSingleton<Serilog.ILogger>(logger));

        await using var app = builder.Build();
        app.UseServiceObservability();
        app.MapGet("/ping", () => Results.Ok());

        await app.StartAsync();
        using var client = app.GetTestClient();

        // Act
        var response = await client.GetAsync("/ping");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var requestEvent = Assert.Single(
            sink.Events,
            logEvent => logEvent.MessageTemplate.Text.StartsWith("HTTP ", StringComparison.Ordinal));
        Assert.Equal("GET", GetScalar(requestEvent, "RequestMethod"));
        Assert.Equal("200", GetScalar(requestEvent, "StatusCode"));
        Assert.Equal("bookings-service", GetScalar(requestEvent, "service_name"));
    }

    private static string? GetScalar(LogEvent logEvent, string propertyName) =>
        logEvent.Properties.TryGetValue(propertyName, out var value) &&
        value is ScalarValue scalar
            ? scalar.Value?.ToString()
            : null;

    private sealed class CollectingSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }
}

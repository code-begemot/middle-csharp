using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace MiddleCsharp.Observability;

public static class ServiceObservabilityExtensions
{
    public static WebApplicationBuilder AddServiceObservability(
        this WebApplicationBuilder builder,
        string serviceName)
    {
        builder.Host.UseSerilog(
            (context, loggerConfiguration) => loggerConfiguration
                .ReadFrom.Configuration(context.Configuration)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("service_name", serviceName)
                .WriteTo.Console(new CompactJsonFormatter()),
            // Several test hosts share one process; keeping the static Log.Logger
            // out of it prevents one host from closing the logger of another.
            // Request logging resolves the host logger from DI instead, so it is
            // not muted by this flag (see UseServiceObservability below).
            preserveStaticLogger: true);

        var otlpEndpoint = ParseEndpoint(builder.Configuration["Otlp:Endpoint"]);

        builder.Services
            .AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddEntityFrameworkCoreInstrumentation(options =>
                    {
                        // The instrumentation sanitizes the SQL it emits; keep the raw
                        // statement in Jaeger so SQL spans are easy to recognize.
                        options.EnrichWithIDbCommand = (activity, command) =>
                        {
                            activity.SetTag("db.statement", command.CommandText);

                            var sql = command.CommandText.ReplaceLineEndings(" ").Trim();
                            activity.DisplayName = sql.Length <= 120 ? sql : sql[..120];
                        };
                    });

                if (otlpEndpoint is not null)
                {
                    tracing.AddOtlpExporter(options => options.Endpoint = otlpEndpoint!);
                }
            })
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddRuntimeInstrumentation()
                .AddPrometheusExporter(options =>
                {
                    // Recent exporter versions do not copy resource attributes into
                    // metric labels by default. The Grafana dashboard groups by
                    // service_name, so it must be present on every metric.
                    options.ResourceConstantLabels = key => key == "service.name";
                }));

        return builder;
    }

    public static WebApplication UseServiceObservability(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            // UseSerilogRequestLogging falls back to Serilog's static Log.Logger,
            // which stays silent with preserveStaticLogger. Take the per-host
            // logger from DI so request completion events reach its sinks.
            options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();

            options.GetLevel = (httpContext, _, _) =>
                httpContext.Request.Path == "/metrics"
                    ? LogEventLevel.Debug
                    : LogEventLevel.Information;
        });

        app.MapPrometheusScrapingEndpoint().DisableHttpMetrics();

        return app;
    }

    private static Uri? ParseEndpoint(string? endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ? uri : null;
}

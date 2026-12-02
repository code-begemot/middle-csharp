using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MiddleCsharp.Events.Application.Abstractions.Caching;
using MiddleCsharp.Events.Infrastructure.Persistence;
using MiddleCsharp.Events.Tests.Caching;

namespace MiddleCsharp.Events.Tests.Hosting;

public sealed class EventsApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = TestJwt.Secret,
                ["Jwt:Issuer"] = TestJwt.Issuer,
                ["Jwt:Audience"] = TestJwt.Audience,
                ["Kafka:BootstrapServers"] = "localhost:9092",
                ["Kafka:ConsumerGroup"] = "events-tests",
                // No Jaeger in unit tests; metrics and /metrics stay enabled.
                ["Otlp:Endpoint"] = string.Empty
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<EventsDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<EventsDbContext>>();

            var databaseName = $"events-http-{Guid.NewGuid()}";

            services.AddDbContext<EventsDbContext>(options =>
                options.UseInMemoryDatabase(databaseName));

            services.RemoveAll<ICacheService>();
            services.AddSingleton<ICacheService>(NullCacheService.Instance);

            // The Kafka consumer and topic initializer must not start in HTTP tests.
            services.RemoveAll<IHostedService>();
        });
    }
}

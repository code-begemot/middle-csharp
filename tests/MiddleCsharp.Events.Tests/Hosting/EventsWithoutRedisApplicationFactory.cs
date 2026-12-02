using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MiddleCsharp.Events.Infrastructure.Persistence;

namespace MiddleCsharp.Events.Tests.Hosting;

/// <summary>
/// Starts the real Events host with the real <c>RedisCache</c>, but points the connection
/// at a closed port. This covers the "service works without Redis" guarantee: startup and
/// requests must succeed while every cache operation fails.
/// </summary>
public sealed class EventsWithoutRedisApplicationFactory : WebApplicationFactory<Program>
{
    private static readonly int RedisPort = TestPorts.FindUnused();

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
                ["Redis:ConnectionString"] = $"127.0.0.1:{RedisPort}",
                ["Otlp:Endpoint"] = string.Empty
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<EventsDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<EventsDbContext>>();

            var databaseName = $"events-without-redis-{Guid.NewGuid()}";

            services.AddDbContext<EventsDbContext>(options =>
                options.UseInMemoryDatabase(databaseName));

            // The Kafka consumer and topic initializer must not start in HTTP tests.
            services.RemoveAll<IHostedService>();
        });
    }
}

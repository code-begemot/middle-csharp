using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Bookings.Infrastructure.Persistence;

namespace MiddleCsharp.Bookings.Tests.Hosting;

public sealed class BookingsApplicationFactory : WebApplicationFactory<Program>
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
                // No Jaeger in unit tests; metrics and /metrics stay enabled.
                ["Otlp:Endpoint"] = string.Empty
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<BookingsDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<BookingsDbContext>>();

            var databaseName = $"bookings-http-{Guid.NewGuid()}";

            services.AddDbContext<BookingsDbContext>(options =>
                options.UseInMemoryDatabase(databaseName));

            // Do not start the background processor and do not connect to Kafka in HTTP tests.
            services.RemoveAll<IHostedService>();
            services.RemoveAll<IBookingEventPublisher>();
            services.AddSingleton<IBookingEventPublisher, FakeBookingEventPublisher>();
        });
    }
}

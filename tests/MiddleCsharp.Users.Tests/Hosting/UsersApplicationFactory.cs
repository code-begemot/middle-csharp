using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiddleCsharp.Users.Infrastructure.Persistence;

namespace MiddleCsharp.Users.Tests.Hosting;

public sealed class UsersApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "users-tests-jwt-secret-at-least-32-characters",
                ["Jwt:Issuer"] = "MiddleCsharp",
                ["Jwt:Audience"] = "MiddleCsharp.Client",
                ["AdminSeed:Login"] = "admin",
                ["AdminSeed:Password"] = "test-only-seed-password",
                // No Jaeger in unit tests; metrics and /metrics stay enabled.
                ["Otlp:Endpoint"] = string.Empty
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<UsersDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<UsersDbContext>>();

            var databaseName = $"users-http-{Guid.NewGuid()}";

            services.AddDbContext<UsersDbContext>(options =>
                options.UseInMemoryDatabase(databaseName));
        });
    }
}

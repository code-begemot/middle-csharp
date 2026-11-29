using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiddleCsharp.Application.Abstractions.Persistence;
using MiddleCsharp.Application.Abstractions.Security;
using MiddleCsharp.Application.Options;
using MiddleCsharp.Infrastructure.Persistence;
using MiddleCsharp.Infrastructure.Persistence.Repositories;
using MiddleCsharp.Infrastructure.Security;

namespace MiddleCsharp.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<AppDbContext>(
            options => options.UseNpgsql(connectionString));

        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITokenGenerator, JwtTokenGenerator>();

        services
            .AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Secret),
                "Jwt:Secret is required. Set it with user-secrets or the Jwt__Secret environment variable.")
            .Validate(
                options => options.Secret.Length >= JwtOptions.MinSecretLength,
                $"Jwt:Secret must be at least {JwtOptions.MinSecretLength} characters long.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Issuer),
                "Jwt:Issuer is required.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Audience),
                "Jwt:Audience is required.")
            .Validate(
                options => options.LifetimeMinutes > 0,
                "Jwt:LifetimeMinutes must be greater than zero.")
            .ValidateOnStart();

        return services;
    }

    public static async Task MigrateDatabaseAsync(this IServiceProvider services)
    {
        if (EF.IsDesignTime)
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (!context.Database.IsRelational())
        {
            return;
        }

        await context.Database.MigrateAsync();
    }
}

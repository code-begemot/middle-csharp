using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Application.Messaging;
using MiddleCsharp.Events.Application.Options;
using MiddleCsharp.Events.Infrastructure.Messaging;
using MiddleCsharp.Events.Infrastructure.Persistence;
using MiddleCsharp.Events.Infrastructure.Persistence.Repositories;

namespace MiddleCsharp.Events.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<EventsDbContext>(
            options => options.UseNpgsql(connectionString));

        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IBookingReservationRepository, BookingReservationRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services
            .AddOptions<KafkaOptions>()
            .Bind(configuration.GetSection(KafkaOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.BootstrapServers),
                "Kafka:BootstrapServers is required.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ConsumerGroup),
                "Kafka:ConsumerGroup is required.")
            .ValidateOnStart();

        services.AddHostedService<KafkaTopicInitializer>();
        services.AddHostedService<BookingEventsConsumer>();

        services.AddSingleton<IBookingRejectedPublisher, KafkaBookingRejectedPublisher>();

        services
            .AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Secret),
                "Jwt:Secret is required.")
            .Validate(
                options => options.Secret.Length >= JwtOptions.MinSecretLength,
                $"Jwt:Secret must be at least {JwtOptions.MinSecretLength} characters long.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Issuer),
                "Jwt:Issuer is required.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Audience),
                "Jwt:Audience is required.")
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
        var context = scope.ServiceProvider.GetRequiredService<EventsDbContext>();

        if (!context.Database.IsRelational())
        {
            return;
        }

        await context.Database.MigrateAsync();
    }
}

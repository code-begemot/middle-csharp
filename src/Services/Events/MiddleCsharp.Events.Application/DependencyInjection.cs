using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiddleCsharp.Events.Application.Caching;
using MiddleCsharp.Events.Application.Concurrency;
using MiddleCsharp.Events.Application.Messaging;
using MiddleCsharp.Events.Application.Services;

namespace MiddleCsharp.Events.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ISeatReservationLock, SeatReservationLock>();

        services
            .AddOptions<CacheOptions>()
            .Bind(configuration.GetSection(CacheOptions.SectionName))
            .Validate(
                options => options.EventTtl > TimeSpan.Zero,
                "Cache:EventTtl must be greater than zero.")
            .Validate(
                options => options.TopEventsTtl > TimeSpan.Zero,
                "Cache:TopEventsTtl must be greater than zero.")
            .ValidateOnStart();

        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IBookingEventHandler, BookingEventHandler>();

        return services;
    }
}

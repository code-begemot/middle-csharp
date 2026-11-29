using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiddleCsharp.Bookings.Application.Concurrency;
using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Bookings.Application.Options;
using MiddleCsharp.Bookings.Application.Processing;
using MiddleCsharp.Bookings.Application.Services;

namespace MiddleCsharp.Bookings.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IBookingStateLock, BookingStateLock>();

        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<BookingProcessor>();
        services.AddScoped<IBookingRejectedHandler, BookingRejectedHandler>();

        services
            .AddOptions<BookingOptions>()
            .Bind(configuration.GetSection(BookingOptions.SectionName))
            .Validate(
                options => options.MaxActiveBookingsPerUser > 0,
                "Booking:MaxActiveBookingsPerUser must be greater than zero.")
            .ValidateOnStart();

        services
            .AddOptions<BookingProcessingOptions>()
            .Bind(configuration.GetSection(BookingProcessingOptions.SectionName))
            .Validate(
                options => options.PollingInterval > TimeSpan.Zero,
                "BookingProcessing:PollingInterval must be greater than zero.")
            .Validate(
                options => options.ProcessingDelay >= TimeSpan.Zero,
                "BookingProcessing:ProcessingDelay must be zero or greater.")
            .ValidateOnStart();

        services
            .AddOptions<OutboxOptions>()
            .Bind(configuration.GetSection(OutboxOptions.SectionName))
            .Validate(
                options => options.PollingInterval > TimeSpan.Zero,
                "Outbox:PollingInterval must be greater than zero.")
            .Validate(
                options => options.BatchSize > 0,
                "Outbox:BatchSize must be greater than zero.")
            .ValidateOnStart();

        services.AddHostedService<BookingProcessingService>();
        services.AddHostedService<OutboxPublishService>();

        return services;
    }
}

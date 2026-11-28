using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiddleCsharp.Application.Concurrency;
using MiddleCsharp.Application.Options;
using MiddleCsharp.Application.Processing;
using MiddleCsharp.Application.Services;
using MiddleCsharp.Domain.Entities;

namespace MiddleCsharp.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ISeatReservationLock, SeatReservationLock>();

        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<AdminSeeder>();
        services.AddScoped<BookingProcessor>();

        services
            .AddOptions<AdminSeedOptions>()
            .Bind(configuration.GetSection(AdminSeedOptions.SectionName))
            .Validate(
                options => options.IsConfigured ||
                           (string.IsNullOrEmpty(options.Login) && string.IsNullOrEmpty(options.Password)),
                "AdminSeed:Login and AdminSeed:Password must be set together.")
            .Validate(
                options => !options.IsConfigured ||
                           options.Login.Trim().Length >= UserConstraints.LoginMinLength,
                $"AdminSeed:Login must be at least {UserConstraints.LoginMinLength} characters long.")
            .Validate(
                options => !options.IsConfigured ||
                           options.Login.Trim().Length <= UserConstraints.LoginMaxLength,
                $"AdminSeed:Login must be at most {UserConstraints.LoginMaxLength} characters long.")
            .Validate(
                options => !options.IsConfigured ||
                           options.Password.Length >= AdminSeedOptions.PasswordMinLength,
                $"AdminSeed:Password must be at least {AdminSeedOptions.PasswordMinLength} characters long.")
            .ValidateOnStart();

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

        services.AddHostedService<BookingProcessingService>();

        return services;
    }

    /// <summary>
    /// Creates the first administrator from configuration after the database schema
    /// is ready. Safe to call on every start: it does nothing once an administrator exists.
    /// </summary>
    public static async Task SeedAdminAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AdminSeeder>().SeedAsync();
    }
}

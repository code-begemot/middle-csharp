using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiddleCsharp.Events.Application.Abstractions.Caching;
using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Application.Caching;
using MiddleCsharp.Events.Application.Concurrency;
using MiddleCsharp.Events.Application.Messaging;
using MiddleCsharp.Events.Application.Services;
using MiddleCsharp.Events.Infrastructure.Persistence;
using MiddleCsharp.Events.Infrastructure.Persistence.Repositories;
using MiddleCsharp.Events.Tests.Caching;

namespace MiddleCsharp.Events.Tests;

internal sealed class TestApplication : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly IServiceScope _scope;

    public TestApplication(
        TimeProvider? timeProvider = null,
        Action<IServiceCollection>? configureServices = null,
        ICacheService? cache = null)
    {
        var databaseName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDbContext<EventsDbContext>(options =>
            options.UseInMemoryDatabase(databaseName));
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IBookingReservationRepository, BookingReservationRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IBookingEventHandler, BookingEventHandler>();
        services.AddSingleton<IBookingRejectedPublisher, FakeBookingRejectedPublisher>();
        services.AddSingleton<ISeatReservationLock, SeatReservationLock>();
        services.AddSingleton(timeProvider ?? TimeProvider.System);
        services.AddOptions<CacheOptions>();
        services.AddSingleton(cache ?? NullCacheService.Instance);

        configureServices?.Invoke(services);

        _serviceProvider = services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });

        _scope = _serviceProvider.CreateScope();
    }

    public IServiceProvider Services => _scope.ServiceProvider;

    public FakeBookingRejectedPublisher Publisher =>
        (FakeBookingRejectedPublisher)Services.GetRequiredService<IBookingRejectedPublisher>();

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    public IServiceScope CreateScope() => _serviceProvider.CreateScope();

    public void Dispose()
    {
        _scope.Dispose();
        _serviceProvider.Dispose();
    }
}

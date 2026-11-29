using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Application.Concurrency;
using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Bookings.Application.Options;
using MiddleCsharp.Bookings.Application.Processing;
using MiddleCsharp.Bookings.Application.Services;
using MiddleCsharp.Bookings.Domain.Entities;
using MiddleCsharp.Bookings.Infrastructure.Persistence;
using MiddleCsharp.Bookings.Infrastructure.Persistence.Repositories;

namespace MiddleCsharp.Bookings.Tests;

internal sealed class TestApplication : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly IServiceScope _scope;

    public TestApplication(
        TimeProvider? timeProvider = null,
        int maxActiveBookingsPerUser = BookingOptions.DefaultMaxActiveBookingsPerUser,
        Action<IServiceCollection>? configureServices = null)
    {
        var databaseName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDbContext<BookingsDbContext>(options =>
            options.UseInMemoryDatabase(databaseName));
        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<BookingProcessor>();
        services.AddScoped<IBookingRejectedHandler, BookingRejectedHandler>();
        services.AddScoped<BookingProcessingService>();
        services.AddScoped<OutboxPublishService>();
        services.AddSingleton<IBookingStateLock, BookingStateLock>();
        services.AddSingleton<IBookingEventPublisher, FakeBookingEventPublisher>();
        services.AddSingleton<IOptions<BookingOptions>>(
            Options.Create(new BookingOptions
            {
                MaxActiveBookingsPerUser = maxActiveBookingsPerUser
            }));
        services.AddSingleton<IOptions<BookingProcessingOptions>>(
            Options.Create(new BookingProcessingOptions
            {
                PollingInterval = TimeSpan.FromMilliseconds(10),
                ProcessingDelay = TimeSpan.Zero
            }));
        services.AddSingleton<IOptions<OutboxOptions>>(
            Options.Create(new OutboxOptions
            {
                PollingInterval = TimeSpan.FromMilliseconds(10),
                BatchSize = 100
            }));
        services.AddSingleton(timeProvider ?? TimeProvider.System);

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

    public FakeBookingEventPublisher Publisher =>
        (FakeBookingEventPublisher)Services.GetRequiredService<IBookingEventPublisher>();

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    public IServiceScope CreateScope() => _serviceProvider.CreateScope();

    public async Task<Booking> CreatePendingBookingAsync(
        Guid eventId,
        Guid userId,
        DateTime? createdAt = null)
    {
        using var scope = _serviceProvider.CreateScope();
        var bookings = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var booking = Booking.CreatePending(
            eventId,
            userId,
            createdAt ?? new DateTime(2025, 1, 10, 10, 0, 0, DateTimeKind.Utc));

        await bookings.AddAsync(booking);
        await unitOfWork.SaveChangesAsync();

        return booking;
    }

    public async Task<Booking> GetBookingAsync(Guid bookingId)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();

        return await context.Bookings
            .AsNoTracking()
            .SingleAsync(stored => stored.Id == bookingId);
    }

    public async Task ConfirmDirectlyAsync(Guid bookingId, DateTime processedAt)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();
        var booking = await context.Bookings.SingleAsync(stored => stored.Id == bookingId);

        booking.Confirm(processedAt);
        await context.SaveChangesAsync();
    }

    public async Task RejectDirectlyAsync(Guid bookingId, DateTime processedAt)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();
        var booking = await context.Bookings.SingleAsync(stored => stored.Id == bookingId);

        booking.Reject(processedAt);
        await context.SaveChangesAsync();
    }

    public async Task CancelDirectlyAsync(Guid bookingId, DateTime cancelledAt)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();
        var booking = await context.Bookings.SingleAsync(stored => stored.Id == bookingId);

        booking.Cancel(cancelledAt);
        await context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<OutboxMessage>> GetPendingOutboxAsync()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();

        return await context.OutboxMessages
            .AsNoTracking()
            .Where(message => message.PublishedAt == null)
            .OrderBy(message => message.Id)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<OutboxMessage>> GetAllOutboxAsync()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();

        return await context.OutboxMessages
            .AsNoTracking()
            .OrderBy(message => message.Id)
            .ToListAsync();
    }

    public Task<int> PublishOutboxAsync() =>
        Services.GetRequiredService<OutboxPublishService>()
            .PublishPendingAsync(CancellationToken.None);

    public void Dispose()
    {
        _scope.Dispose();
        _serviceProvider.Dispose();
    }
}

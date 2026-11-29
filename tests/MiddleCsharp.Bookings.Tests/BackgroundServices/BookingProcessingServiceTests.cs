using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MiddleCsharp.Bookings.Application.Processing;
using MiddleCsharp.Bookings.Domain.Enums;

namespace MiddleCsharp.Bookings.Tests.BackgroundServices;

public class BookingProcessingServiceTests
{
    private static readonly DateTimeOffset Now =
        new(2025, 1, 10, 10, 0, 5, TimeSpan.Zero);

    [Fact]
    public async Task ProcessPendingAsync_PendingBooking_ConfirmsAndQueuesConfirmation()
    {
        // Arrange
        using var app = new TestApplication(new FixedTimeProvider(Now));
        var booking = await app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        var service = CreateService(app, new FixedTimeProvider(Now), TimeSpan.Zero, TimeSpan.Zero);

        // Act
        var processed = await service.ProcessPendingAsync(CancellationToken.None);

        // Assert
        Assert.Equal(1, processed);
        Assert.Equal(BookingStatus.Confirmed, (await app.GetBookingAsync(booking.Id)).Status);
        Assert.Single(await app.GetPendingOutboxAsync());
    }

    [Fact]
    public async Task ProcessPendingAsync_NoPendingBookings_ReturnsZero()
    {
        using var app = new TestApplication(new FixedTimeProvider(Now));
        var service = CreateService(app, new FixedTimeProvider(Now), TimeSpan.Zero, TimeSpan.Zero);

        var processed = await service.ProcessPendingAsync(CancellationToken.None);

        Assert.Equal(0, processed);
    }

    [Fact]
    public async Task ProcessPendingAsync_MultiplePendingBookings_ConfirmsAll()
    {
        // Arrange
        using var app = new TestApplication(new FixedTimeProvider(Now));
        var first = await app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        var second = await app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        var service = CreateService(app, new FixedTimeProvider(Now), TimeSpan.Zero, TimeSpan.Zero);

        // Act
        var processed = await service.ProcessPendingAsync(CancellationToken.None);

        // Assert
        Assert.Equal(2, processed);
        Assert.Equal(BookingStatus.Confirmed, (await app.GetBookingAsync(first.Id)).Status);
        Assert.Equal(BookingStatus.Confirmed, (await app.GetBookingAsync(second.Id)).Status);
        Assert.Equal(2, (await app.GetPendingOutboxAsync()).Count);
    }

    [Fact]
    public async Task ProcessPendingAsync_StartsDelaysInParallel()
    {
        // Arrange
        using var app = new TestApplication(new FixedTimeProvider(Now));
        var bookings = new List<Guid>();

        for (var i = 0; i < 4; i++)
        {
            var booking = await app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid());
            bookings.Add(booking.Id);
        }

        var timeProvider = new DelayTrackingTimeProvider(bookings.Count);
        var service = CreateService(
            app,
            timeProvider,
            TimeSpan.Zero,
            TimeSpan.FromSeconds(30));
        using var cancellationTokenSource = new CancellationTokenSource();

        // Act
        var processing = service.ProcessPendingAsync(cancellationTokenSource.Token);

        try
        {
            await timeProvider.ExpectedDelaysStarted.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            cancellationTokenSource.Cancel();
        }

        // Assert
        Assert.Equal(bookings.Count, timeProvider.MaxActiveDelays);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processing);

        foreach (var bookingId in bookings)
        {
            Assert.Equal(BookingStatus.Pending, (await app.GetBookingAsync(bookingId)).Status);
        }
    }

    [Fact]
    public async Task ExecuteAsync_PendingBooking_ProcessesItAndStopsByCancellation()
    {
        // Arrange
        using var app = new TestApplication(new FixedTimeProvider(Now));
        var booking = await app.CreatePendingBookingAsync(Guid.NewGuid(), Guid.NewGuid());
        var service = CreateService(
            app,
            new FixedTimeProvider(Now),
            TimeSpan.FromMilliseconds(10),
            TimeSpan.Zero);
        using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        // Act
        await service.StartAsync(cancellationTokenSource.Token);

        while ((await app.GetBookingAsync(booking.Id)).Status == BookingStatus.Pending)
        {
            await Task.Delay(50);
        }

        await service.StopAsync(CancellationToken.None);

        // Assert
        Assert.Equal(BookingStatus.Confirmed, (await app.GetBookingAsync(booking.Id)).Status);
    }

    private static BookingProcessingService CreateService(
        TestApplication app,
        TimeProvider timeProvider,
        TimeSpan pollingInterval,
        TimeSpan processingDelay)
    {
        var scopeFactory = app.Services.GetRequiredService<IServiceScopeFactory>();

        return new BookingProcessingService(
            scopeFactory,
            Options.Create(new BookingProcessingOptions
            {
                PollingInterval = pollingInterval,
                ProcessingDelay = processingDelay
            }),
            timeProvider,
            NullLogger<BookingProcessingService>.Instance);
    }
}

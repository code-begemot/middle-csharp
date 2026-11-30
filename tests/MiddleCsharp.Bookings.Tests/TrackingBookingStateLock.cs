using MiddleCsharp.Bookings.Application.Concurrency;

namespace MiddleCsharp.Bookings.Tests;

internal sealed class TrackingBookingStateLock : IBookingStateLock
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public bool IsHeld => _semaphore.CurrentCount == 0;

    public Task WaitAsync(CancellationToken cancellationToken = default) =>
        _semaphore.WaitAsync(cancellationToken);

    public void Release() => _semaphore.Release();
}

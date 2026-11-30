namespace MiddleCsharp.Bookings.Application.Concurrency;

/// <summary>
/// One <see cref="SemaphoreSlim"/> shared by the whole process. It queues all booking
/// state transitions so a cancellation cannot race with a background confirmation.
/// A multi-instance deployment needs a database row lock or optimistic concurrency.
/// </summary>
internal sealed class BookingStateLock : IBookingStateLock
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public Task WaitAsync(CancellationToken cancellationToken = default) =>
        _semaphore.WaitAsync(cancellationToken);

    public void Release() => _semaphore.Release();
}

namespace MiddleCsharp.Events.Application.Concurrency;

/// <summary>
/// One <see cref="SemaphoreSlim"/> shared by the whole process. It queues all bookings,
/// cancellations and confirmations across every event. This is sufficient for a single
/// instance; a multi-instance deployment needs a database row lock or optimistic
/// concurrency instead.
/// </summary>
internal sealed class SeatReservationLock : ISeatReservationLock
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public Task WaitAsync(CancellationToken cancellationToken = default) =>
        _semaphore.WaitAsync(cancellationToken);

    public void Release() => _semaphore.Release();
}

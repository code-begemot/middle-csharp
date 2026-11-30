namespace MiddleCsharp.Bookings.Application.Concurrency;

/// <summary>
/// Serializes booking creation, cancellation and background confirmation inside one
/// process. The lock is process-wide and does not coordinate several API instances:
/// in a multi-instance deployment status changes must be protected at the database level,
/// for example with optimistic concurrency or a row lock.
/// </summary>
public interface IBookingStateLock
{
    Task WaitAsync(CancellationToken cancellationToken = default);

    void Release();
}

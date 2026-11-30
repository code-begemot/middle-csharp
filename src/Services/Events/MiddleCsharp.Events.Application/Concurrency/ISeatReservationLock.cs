namespace MiddleCsharp.Events.Application.Concurrency;

/// <summary>
/// Serializes seat reservation, cancellation and background confirmation inside one
/// process. The lock is process-wide and does not coordinate several API instances:
/// in a multi-instance deployment seat changes must be protected at the database level,
/// for example by locking the event row with SELECT ... FOR UPDATE inside a transaction.
/// </summary>
public interface ISeatReservationLock
{
    Task WaitAsync(CancellationToken cancellationToken = default);

    void Release();
}

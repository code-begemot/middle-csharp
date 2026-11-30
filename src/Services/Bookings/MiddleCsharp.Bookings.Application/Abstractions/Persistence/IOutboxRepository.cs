using MiddleCsharp.Bookings.Domain.Entities;

namespace MiddleCsharp.Bookings.Application.Abstractions.Persistence;

public interface IOutboxRepository
{
    Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OutboxMessage>> GetPendingAsync(
        int batchSize,
        CancellationToken cancellationToken = default);
}

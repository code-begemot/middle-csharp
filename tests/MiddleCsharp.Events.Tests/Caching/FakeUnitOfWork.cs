using MiddleCsharp.Events.Application.Abstractions.Persistence;

namespace MiddleCsharp.Events.Tests.Caching;

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    private readonly List<string> _journal;

    public FakeUnitOfWork(List<string> journal)
    {
        _journal = journal;
    }

    public int SaveCalls { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCalls++;
        _journal.Add("db:save");

        return Task.FromResult(1);
    }

    public void ClearChanges() => _journal.Add("db:clear");
}

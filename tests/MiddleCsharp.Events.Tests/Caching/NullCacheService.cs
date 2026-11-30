using MiddleCsharp.Events.Application.Abstractions.Caching;

namespace MiddleCsharp.Events.Tests.Caching;

internal sealed class NullCacheService : ICacheService
{
    public static NullCacheService Instance { get; } = new();

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(default(T?));

    public Task SetAsync<T>(
        string key,
        T value,
        TimeSpan ttl,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

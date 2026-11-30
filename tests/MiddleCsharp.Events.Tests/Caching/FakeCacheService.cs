using MiddleCsharp.Events.Application.Abstractions.Caching;

namespace MiddleCsharp.Events.Tests.Caching;

internal sealed class FakeCacheService : ICacheService
{
    private readonly Dictionary<string, object?> _values = new();
    private readonly List<string>? _sharedJournal;

    public FakeCacheService(List<string>? sharedJournal = null)
    {
        _sharedJournal = sharedJournal;
    }

    public List<CacheSet> Sets { get; } = [];

    public List<string> RemovedKeys { get; } = [];

    public List<string> Journal { get; } = [];

    public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        Record($"cache:get:{key}");

        return Task.FromResult(
            _values.TryGetValue(key, out var value) ? (T?)value : default);
    }

    public Task SetAsync<T>(
        string key,
        T value,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        _values[key] = value;
        Sets.Add(new CacheSet(key, ttl, value));
        Record($"cache:set:{key}");

        return Task.CompletedTask;
    }

    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        _values.Remove(key);
        RemovedKeys.Add(key);
        Record($"cache:remove:{key}");

        return Task.CompletedTask;
    }

    public void Preload<T>(string key, T value) => _values[key] = value;

    public bool Contains(string key) => _values.ContainsKey(key);

    private void Record(string entry)
    {
        Journal.Add(entry);
        _sharedJournal?.Add(entry);
    }
}

internal sealed record CacheSet(string Key, TimeSpan Ttl, object? Value);

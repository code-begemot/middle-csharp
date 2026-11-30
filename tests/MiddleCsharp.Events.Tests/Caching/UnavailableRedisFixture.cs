using StackExchange.Redis;

namespace MiddleCsharp.Events.Tests.Caching;

/// <summary>
/// Owns a Redis connection that points to a closed port, so every cache operation
/// fails the same way it does when Redis is unavailable.
/// </summary>
public sealed class UnavailableRedisFixture : IDisposable
{
    public UnavailableRedisFixture()
    {
        Connection = ConnectionMultiplexer.Connect(CreateOptions(TestPorts.FindUnused()));
    }

    public IConnectionMultiplexer Connection { get; }

    public void Dispose() => Connection.Dispose();

    private static ConfigurationOptions CreateOptions(int port)
    {
        var options = ConfigurationOptions.Parse($"127.0.0.1:{port}");
        options.AbortOnConnectFail = false;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        options.ConnectRetry = 1;
        options.ConnectTimeout = 500;
        options.SyncTimeout = 500;
        options.AsyncTimeout = 500;

        return options;
    }
}

using StackExchange.Redis;
using Testcontainers.Redis;

namespace MiddleCsharp.IntegrationTests;

/// <summary>
/// One Redis container hosts all cache integration tests.
/// </summary>
public sealed class RedisFixture : IAsyncLifetime
{
    public RedisContainer Container { get; } =
        new RedisBuilder("redis:7.2-alpine").Build();

    public IConnectionMultiplexer Connection { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await Container.StartAsync();
        Connection = await ConnectionMultiplexer.ConnectAsync(Container.GetConnectionString());
    }

    public async Task DisposeAsync()
    {
        if (Connection is not null)
        {
            await Connection.DisposeAsync();
        }

        await Container.DisposeAsync();
    }
}

namespace MiddleCsharp.IntegrationTests;

public static class RedisCollection
{
    public const string Name = "redis";
}

[CollectionDefinition(RedisCollection.Name, DisableParallelization = true)]
public sealed class RedisCollectionDefinition : ICollectionFixture<RedisFixture>
{
}

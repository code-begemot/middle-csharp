using Npgsql;
using Testcontainers.PostgreSql;

namespace MiddleCsharp.IntegrationTests;

/// <summary>
/// One PostgreSQL container hosts three independent databases, one per service.
/// The databases are created once per test run and recreated per test class.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private const string UsersDatabase = "users_tests";
    private const string EventsDatabase = "events_tests";
    private const string BookingsDatabase = "bookings_tests";

    public PostgreSqlContainer Container { get; } =
        new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("postgres")
            .Build();

    public string UsersConnectionString => BuildConnectionString(UsersDatabase);

    public string EventsConnectionString => BuildConnectionString(EventsDatabase);

    public string BookingsConnectionString => BuildConnectionString(BookingsDatabase);

    public async Task InitializeAsync()
    {
        await Container.StartAsync();

        await CreateDatabaseAsync(UsersDatabase);
        await CreateDatabaseAsync(EventsDatabase);
        await CreateDatabaseAsync(BookingsDatabase);
    }

    public Task DisposeAsync() => Container.DisposeAsync().AsTask();

    private string BuildConnectionString(string database) =>
        new NpgsqlConnectionStringBuilder(Container.GetConnectionString())
        {
            Database = database
        }.ConnectionString;

    private async Task CreateDatabaseAsync(string database)
    {
        await using var connection = new NpgsqlConnection(Container.GetConnectionString());
        await connection.OpenAsync();

        await using var command = new NpgsqlCommand(
            $"CREATE DATABASE \"{database}\"",
            connection);

        await command.ExecuteNonQueryAsync();
    }
}

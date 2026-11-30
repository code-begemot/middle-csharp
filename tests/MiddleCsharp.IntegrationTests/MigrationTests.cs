using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Bookings.Infrastructure.Persistence;
using MiddleCsharp.Events.Infrastructure.Persistence;
using MiddleCsharp.Users.Infrastructure.Persistence;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class MigrationTests
{
    private readonly PostgresFixture _fixture;

    public MigrationTests(PostgresFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Users_Migration_CreatesOnlyUsersSchema()
    {
        // Arrange
        await using var context = CreateUsersContext();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();

        // Act
        var tables = await QueryTablesAsync(_fixture.UsersConnectionString);
        var columns = await QueryColumnsAsync(_fixture.UsersConnectionString, "users");
        var uniqueIndexes = await PostgresQuery.StringsAsync(
            _fixture.UsersConnectionString,
            """
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = current_schema()
              AND tablename = 'users'
              AND indexdef LIKE '%UNIQUE%'
            """);

        // Assert
        Assert.Equal(new[] { "__EFMigrationsHistory", "users" }, tables.OrderBy(name => name));
        Assert.Equal(
            new[] { "id", "login", "password_hash", "role" },
            columns.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Contains("IX_users_login", uniqueIndexes);
        Assert.Contains(
            await context.Database.GetAppliedMigrationsAsync(),
            migration => migration.EndsWith("InitialCreate", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Events_Migration_CreatesOnlyEventsSchema()
    {
        // Arrange
        await using var context = CreateEventsContext();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();

        // Act
        var tables = await QueryTablesAsync(_fixture.EventsConnectionString);
        var columns = await QueryColumnsAsync(_fixture.EventsConnectionString, "events");
        var reservationColumns = await QueryColumnsAsync(_fixture.EventsConnectionString, "booking_reservations");
        var indexes = await PostgresQuery.StringsAsync(
            _fixture.EventsConnectionString,
            """
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = current_schema()
              AND tablename = 'events'
            """);
        var foreignKeys = await PostgresQuery.StringsAsync(
            _fixture.EventsConnectionString,
            """
            SELECT constraint_name
            FROM information_schema.table_constraints
            WHERE table_schema = current_schema()
              AND table_name = 'booking_reservations'
              AND constraint_type = 'FOREIGN KEY'
            """);

        // Assert
        Assert.Equal(
            new[] { "__EFMigrationsHistory", "booking_reservations", "events" },
            tables.OrderBy(name => name));
        Assert.Equal(
            new[] { "available_seats", "description", "end_at", "id", "start_at", "title", "total_seats" },
            columns.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(
            new[] { "booking_id", "event_id", "processed_at", "released_at", "seats", "status" },
            reservationColumns.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Contains("IX_events_start_at", indexes);
        Assert.Contains("IX_booking_reservations_event_id", await PostgresQuery.StringsAsync(
            _fixture.EventsConnectionString,
            """
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = current_schema()
              AND tablename = 'booking_reservations'
            """));
        // Rejected reservations are stored for events that may not exist, so the
        // projection intentionally has no foreign key back to events.
        Assert.Empty(foreignKeys);
        Assert.DoesNotContain("bookings", tables);
    }

    [Fact]
    public async Task Bookings_Migration_CreatesOnlyBookingsSchemaWithoutForeignKeys()
    {
        // Arrange
        await using var context = CreateBookingsContext();
        await context.Database.EnsureDeletedAsync();
        await context.Database.MigrateAsync();

        // Act
        var tables = await QueryTablesAsync(_fixture.BookingsConnectionString);
        var columns = await QueryColumnsAsync(_fixture.BookingsConnectionString, "bookings");
        var outboxColumns = await QueryColumnsAsync(_fixture.BookingsConnectionString, "outbox_messages");
        var indexes = await PostgresQuery.StringsAsync(
            _fixture.BookingsConnectionString,
            """
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = current_schema()
              AND tablename = 'bookings'
            """);
        var outboxIndexes = await PostgresQuery.StringsAsync(
            _fixture.BookingsConnectionString,
            """
            SELECT indexname
            FROM pg_indexes
            WHERE schemaname = current_schema()
              AND tablename = 'outbox_messages'
            """);
        var foreignKeys = await PostgresQuery.StringsAsync(
            _fixture.BookingsConnectionString,
            """
            SELECT constraint_name
            FROM information_schema.table_constraints
            WHERE table_schema = current_schema()
              AND table_name = 'bookings'
              AND constraint_type = 'FOREIGN KEY'
            """);

        // Assert
        Assert.Equal(
            new[] { "__EFMigrationsHistory", "bookings", "outbox_messages" },
            tables.OrderBy(name => name));
        Assert.Equal(
            new[] { "cancelled_at", "created_at", "event_id", "id", "processed_at", "status", "user_id" },
            columns.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(
            new[] { "created_at", "id", "key", "payload", "published_at", "topic" },
            outboxColumns.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Contains("IX_bookings_status_created_at", indexes);
        Assert.Contains("IX_bookings_user_id_status", indexes);
        Assert.Contains("ix_outbox_messages_pending", outboxIndexes);
        Assert.Empty(foreignKeys);
        Assert.DoesNotContain("events", tables);
        Assert.DoesNotContain("users", tables);
    }

    private UsersDbContext CreateUsersContext() =>
        new(new DbContextOptionsBuilder<UsersDbContext>()
            .UseNpgsql(_fixture.UsersConnectionString)
            .Options);

    private EventsDbContext CreateEventsContext() =>
        new(new DbContextOptionsBuilder<EventsDbContext>()
            .UseNpgsql(_fixture.EventsConnectionString)
            .Options);

    private BookingsDbContext CreateBookingsContext() =>
        new(new DbContextOptionsBuilder<BookingsDbContext>()
            .UseNpgsql(_fixture.BookingsConnectionString)
            .Options);

    private static Task<List<string>> QueryTablesAsync(string connectionString) =>
        PostgresQuery.StringsAsync(
            connectionString,
            """
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema = current_schema()
              AND table_type = 'BASE TABLE'
            """);

    private static Task<List<string>> QueryColumnsAsync(string connectionString, string tableName) =>
        PostgresQuery.StringsAsync(
            connectionString,
            $"""
            SELECT column_name
            FROM information_schema.columns
            WHERE table_schema = current_schema()
              AND table_name = '{tableName}'
            """);
}

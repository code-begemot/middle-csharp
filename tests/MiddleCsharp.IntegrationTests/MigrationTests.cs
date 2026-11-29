using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class MigrationTests : RepositoryTestBase
{
    public MigrationTests(PostgresFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task Migrate_AppliesAllMigrations()
    {
        // Act
        var appliedMigrations = await Context.Database.GetAppliedMigrationsAsync();

        // Assert
        Assert.Contains(
            appliedMigrations,
            migration => migration.EndsWith("InitialCreate", StringComparison.Ordinal));
        Assert.Contains(
            appliedMigrations,
            migration => migration.EndsWith("AddUsersAndBookingOwners", StringComparison.Ordinal));
        Assert.Contains(
            appliedMigrations,
            migration => migration.EndsWith("WidenPasswordHash", StringComparison.Ordinal));
        Assert.Contains(
            appliedMigrations,
            migration => migration.EndsWith("NormalizeUserLogins", StringComparison.Ordinal));
        Assert.Contains(
            appliedMigrations,
            migration => migration.EndsWith("AddBookingCancelledAt", StringComparison.Ordinal));
        Assert.Contains(
            appliedMigrations,
            migration => migration.EndsWith("RestrictUserBookingDeletion", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Migrate_CreatesExpectedTablesAndColumns()
    {
        // Act
        var tables = await QueryStringsAsync(
            """
            SELECT table_name AS "Value"
            FROM information_schema.tables
            WHERE table_schema = current_schema()
              AND table_type = 'BASE TABLE'
            """);

        var eventColumns = await QueryStringsAsync(
            """
            SELECT column_name AS "Value"
            FROM information_schema.columns
            WHERE table_schema = current_schema()
              AND table_name = 'events'
            """);

        var bookingColumns = await QueryStringsAsync(
            """
            SELECT column_name AS "Value"
            FROM information_schema.columns
            WHERE table_schema = current_schema()
              AND table_name = 'bookings'
            """);

        var userColumns = await QueryStringsAsync(
            """
            SELECT column_name AS "Value"
            FROM information_schema.columns
            WHERE table_schema = current_schema()
              AND table_name = 'users'
            """);

        // Assert
        Assert.Contains("events", tables);
        Assert.Contains("bookings", tables);
        Assert.Contains("users", tables);
        Assert.Equal(
            new[] { "available_seats", "description", "end_at", "id", "start_at", "title", "total_seats" },
            eventColumns.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(
            new[] { "cancelled_at", "created_at", "event_id", "id", "processed_at", "status", "user_id" },
            bookingColumns.OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(
            new[] { "id", "login", "password_hash", "role" },
            userColumns.OrderBy(name => name, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Schema_UsersLogin_HasUniqueIndex()
    {
        // Act
        var uniqueIndexes = await QueryStringsAsync(
            """
            SELECT indexname AS "Value"
            FROM pg_indexes
            WHERE schemaname = current_schema()
              AND tablename = 'users'
              AND indexdef LIKE '%UNIQUE%'
            """);

        // Assert
        Assert.Contains("IX_users_login", uniqueIndexes);
    }

    [Fact]
    public async Task Schema_BookingEventForeignKey_UsesCascadeDelete()
    {
        // Act
        var foreignKeys = await QueryForeignKeysAsync("bookings", "event_id");

        // Assert
        var foreignKey = Assert.Single(foreignKeys);
        Assert.Equal("events", foreignKey.ReferencedTable);
        Assert.Equal("id", foreignKey.ReferencedColumn);
        Assert.Equal("CASCADE", foreignKey.DeleteRule);
    }

    [Fact]
    public async Task Schema_BookingUserForeignKey_UsesRestrictDelete()
    {
        // Act
        var foreignKeys = await QueryForeignKeysAsync("bookings", "user_id");

        // Assert
        var foreignKey = Assert.Single(foreignKeys);
        Assert.Equal("users", foreignKey.ReferencedTable);
        Assert.Equal("id", foreignKey.ReferencedColumn);
        Assert.Equal("RESTRICT", foreignKey.DeleteRule);
    }

    [Fact]
    public async Task DatabaseRestrict_PreventsUserDeletion_WhenBookingExists()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var user = await AddUserAsync();
        await AddPendingBookingAsync(createdEvent.Id, user.Id);

        // Act
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            Context.Database.ExecuteSqlRawAsync(
                "DELETE FROM users WHERE id = {0}",
                user.Id));

        // Assert
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, exception.SqlState);
    }

    [Fact]
    public async Task DatabaseCascade_DeletesBookings_WhenEventIsDeleted()
    {
        // Arrange
        var createdEvent = await AddEventAsync();
        var booking = await AddPendingBookingAsync(createdEvent.Id);

        await using (var deleteContext = CreateContext())
        {
            var storedEvent = await deleteContext.Events
                .SingleAsync(evt => evt.Id == createdEvent.Id);
            deleteContext.Events.Remove(storedEvent);
            await deleteContext.SaveChangesAsync();
        }

        // Assert
        await using var context = CreateContext();
        Assert.Null(await context.Events.SingleOrDefaultAsync(evt => evt.Id == createdEvent.Id));
        Assert.Null(await context.Bookings.SingleOrDefaultAsync(stored => stored.Id == booking.Id));
    }

    [Fact]
    public async Task Schema_UsersPasswordHash_IsWideEnoughForPbkdf2()
    {
        // Act
        var maxLength = await Context.Database
            .SqlQueryRaw<int>(
                """
                SELECT character_maximum_length AS "Value"
                FROM information_schema.columns
                WHERE table_schema = current_schema()
                  AND table_name = 'users'
                  AND column_name = 'password_hash'
                """)
            .SingleAsync();

        // Assert
        Assert.Equal(256, maxLength);
    }

    [Fact]
    public async Task Migrate_NormalizesExistingLoginsToLowerCase()
    {
        // Arrange: a database created before the login normalization migration.
        await Context.Database.EnsureDeletedAsync();

        var migrator = Context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("AddUsersAndBookingOwners");

        var userId = Guid.NewGuid();

        await Context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO users (id, login, password_hash, role)
            VALUES ({0}, 'MixedCase', 'TEST-PASSWORD-HASH', 'User');
            """,
            userId);

        // Act
        await migrator.MigrateAsync();

        // Assert
        var storedLogin = await Context.Database
            .SqlQueryRaw<string>(
                """SELECT login AS "Value" FROM users WHERE id = {0}""",
                userId)
            .SingleAsync();

        Assert.Equal("mixedcase", storedLogin);
    }

    [Fact]
    public async Task Migrate_BackfillsLegacyUserForBookingsWithoutOwner()
    {
        // Arrange: emulate a database from the previous sprint with an ownerless booking.
        await Context.Database.EnsureDeletedAsync();

        var migrator = Context.Database.GetService<IMigrator>();
        await migrator.MigrateAsync("InitialCreate");

        var eventId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();

        await Context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO events (id, title, description, start_at, end_at, total_seats, available_seats)
            VALUES ({0}, 'Legacy event', NULL, '2025-01-10T10:00:00', '2025-01-10T11:00:00', 10, 9);

            INSERT INTO bookings (id, event_id, status, created_at)
            VALUES ({1}, {0}, 'Pending', '2025-01-10T10:00:00Z');
            """,
            eventId,
            bookingId);

        // Act
        await migrator.MigrateAsync();

        // Assert
        var legacyUserId = await Context.Database
            .SqlQueryRaw<Guid>("""SELECT id AS "Value" FROM users WHERE login = 'legacy'""")
            .SingleAsync();

        var bookingOwnerId = await Context.Database
            .SqlQueryRaw<Guid>(
                """SELECT user_id AS "Value" FROM bookings WHERE id = {0}""",
                bookingId)
            .SingleAsync();

        Assert.Equal(legacyUserId, bookingOwnerId);
    }

    private async Task<List<string>> QueryStringsAsync(string sql) =>
        await Context.Database.SqlQueryRaw<string>(sql).ToListAsync();

    private async Task<List<ForeignKeyMetadata>> QueryForeignKeysAsync(
        string tableName,
        string columnName) =>
        await Context.Database
            .SqlQueryRaw<ForeignKeyMetadata>(
                """
                SELECT ccu.table_name AS "ReferencedTable",
                       ccu.column_name AS "ReferencedColumn",
                       rc.delete_rule AS "DeleteRule"
                FROM information_schema.referential_constraints rc
                JOIN information_schema.key_column_usage kcu
                  ON kcu.constraint_name = rc.constraint_name
                 AND kcu.constraint_schema = rc.constraint_schema
                JOIN information_schema.constraint_column_usage ccu
                  ON ccu.constraint_name = rc.unique_constraint_name
                 AND ccu.constraint_schema = rc.unique_constraint_schema
                WHERE kcu.table_schema = current_schema()
                  AND kcu.table_name = {0}
                  AND kcu.column_name = {1}
                """,
                tableName,
                columnName)
            .ToListAsync();

    private sealed class ForeignKeyMetadata
    {
        public string ReferencedTable { get; set; } = null!;
        public string ReferencedColumn { get; set; } = null!;
        public string DeleteRule { get; set; } = null!;
    }
}

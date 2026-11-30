using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Users.Application.Abstractions.Persistence;
using MiddleCsharp.Users.Domain.Entities;
using MiddleCsharp.Users.Domain.Enums;
using MiddleCsharp.Users.Infrastructure.Persistence;
using MiddleCsharp.Users.Infrastructure.Persistence.Repositories;
using Npgsql;

namespace MiddleCsharp.IntegrationTests;

public abstract class UsersRepositoryTestBase : IAsyncLifetime
{
    protected UsersRepositoryTestBase(PostgresFixture fixture)
    {
        Fixture = fixture;
    }

    protected PostgresFixture Fixture { get; }

    internal UsersDbContext Context { get; private set; } = null!;
    internal IUserRepository Users { get; private set; } = null!;
    internal IUnitOfWork UnitOfWork { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Context = CreateContext();
        await Context.Database.EnsureDeletedAsync();
        await Context.Database.MigrateAsync();

        Users = new UserRepository(Context);
        UnitOfWork = new UnitOfWork(Context);
    }

    public async Task DisposeAsync()
    {
        await Context.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
    }

    internal UsersDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<UsersDbContext>()
            .UseNpgsql(Fixture.UsersConnectionString)
            .Options;

        return new UsersDbContext(options);
    }

    protected async Task<User> AddUserAsync(
        string login = "alice",
        UserRole role = UserRole.User)
    {
        var user = User.Create(login, "TEST-PASSWORD-HASH", role);

        await Users.AddAsync(user);
        await UnitOfWork.SaveChangesAsync();

        return user;
    }
}

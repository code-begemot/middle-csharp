using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Users.Application.Exceptions;
using MiddleCsharp.Users.Domain.Entities;
using MiddleCsharp.Users.Domain.Enums;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class UsersRepositoryTests : UsersRepositoryTestBase
{
    public UsersRepositoryTests(PostgresFixture fixture)
        : base(fixture)
    {
    }

    [Fact]
    public async Task AddAsync_ThenGetByLogin_ReturnsUser()
    {
        // Arrange
        var user = await AddUserAsync("alice", UserRole.Admin);

        // Act
        var stored = await Users.GetByLoginAsync("alice");

        // Assert
        Assert.NotNull(stored);
        Assert.Equal(user.Id, stored.Id);
        Assert.Equal("alice", stored.Login);
        Assert.Equal("TEST-PASSWORD-HASH", stored.PasswordHash);
        Assert.Equal(UserRole.Admin, stored.Role);
    }

    [Fact]
    public async Task GetByLoginAsync_UnknownLogin_ReturnsNull()
    {
        var stored = await Users.GetByLoginAsync("unknown");

        Assert.Null(stored);
    }

    [Fact]
    public async Task AddAsync_DuplicateLogin_ThrowsUniqueViolation()
    {
        // Arrange
        await AddUserAsync("alice");

        // Act
        var exception = await Assert.ThrowsAsync<DuplicateKeyException>(
            () => AddUserAsync("alice"));

        // Assert
        Assert.Equal("IX_users_login", exception.ConstraintName);
    }

    [Fact]
    public async Task AnyAdminAsync_TracksAdmins()
    {
        // Arrange
        await AddUserAsync("alice", UserRole.User);

        // Act & Assert
        Assert.False(await Users.AnyAdminAsync());

        await AddUserAsync("root", UserRole.Admin);
        Assert.True(await Users.AnyAdminAsync());
    }

    [Fact]
    public async Task ConcurrentInsertOfSameLogin_LeavesExactlyOneUser()
    {
        // Arrange
        var first = User.Create("race", "TEST-PASSWORD-HASH");
        var second = User.Create("race", "TEST-PASSWORD-HASH");

        // Act
        var results = await Task.WhenAll(
            InsertAsync(first),
            InsertAsync(second));

        // Assert
        Assert.Single(results, result => result is null);
        Assert.Single(results, result => result is DuplicateKeyException);

        await using var context = CreateContext();
        Assert.Equal(1, await context.Users.CountAsync(user => user.Login == "race"));
    }

    private async Task<Exception?> InsertAsync(User user)
    {
        await using var context = CreateContext();
        var repository = new MiddleCsharp.Users.Infrastructure.Persistence.Repositories.UserRepository(context);
        var unitOfWork = new MiddleCsharp.Users.Infrastructure.Persistence.UnitOfWork(context);

        try
        {
            await repository.AddAsync(user);
            await unitOfWork.SaveChangesAsync();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}

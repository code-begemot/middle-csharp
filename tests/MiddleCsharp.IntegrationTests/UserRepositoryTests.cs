using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Domain.Enums;

namespace MiddleCsharp.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class UserRepositoryTests : RepositoryTestBase
{
    public UserRepositoryTests(PostgresFixture fixture)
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
        // Act
        var stored = await Users.GetByLoginAsync("unknown");

        // Assert
        Assert.Null(stored);
    }

    [Fact]
    public async Task AddAsync_DuplicateLogin_ThrowsUniqueViolation()
    {
        // Arrange
        await AddUserAsync("alice");

        // Act + Assert
        await Assert.ThrowsAsync<DbUpdateException>(
            () => AddUserAsync("alice"));
    }

    [Fact]
    public async Task AddAsync_LoginIsCaseSensitive()
    {
        // Arrange
        await AddUserAsync("alice");

        // Act
        var upperCase = await AddUserAsync("ALICE");

        // Assert
        Assert.NotNull(await Users.GetByLoginAsync("alice"));
        Assert.NotNull(await Users.GetByLoginAsync("ALICE"));
        Assert.NotEqual(
            (await Users.GetByLoginAsync("alice"))!.Id,
            upperCase.Id);
    }
}

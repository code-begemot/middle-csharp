using MiddleCsharp.Application.Exceptions;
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
        var exception = await Assert.ThrowsAsync<DuplicateKeyException>(
            () => AddUserAsync("alice"));

        Assert.Equal("IX_users_login", exception.ConstraintName);
    }

    [Fact]
    public async Task AddAsync_LoginDifferingOnlyByCase_ThrowsUniqueViolation()
    {
        // Arrange
        await AddUserAsync("alice");

        // Act + Assert
        await Assert.ThrowsAsync<DuplicateKeyException>(() => AddUserAsync("ALICE"));
    }

    [Fact]
    public async Task AnyAdminAsync_WithoutAdmins_ReturnsFalse()
    {
        // Arrange
        await AddUserAsync("alice", UserRole.User);

        // Act & Assert
        Assert.False(await Users.AnyAdminAsync());
    }

    [Fact]
    public async Task AnyAdminAsync_WithAdmin_ReturnsTrue()
    {
        // Arrange
        await AddUserAsync("root", UserRole.Admin);

        // Act & Assert
        Assert.True(await Users.AnyAdminAsync());
    }
}

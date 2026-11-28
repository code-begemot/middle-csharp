using MiddleCsharp.Domain.Entities;
using MiddleCsharp.Domain.Enums;
using MiddleCsharp.Domain.Exceptions;

namespace MiddleCsharp.Tests.Models;

public class UserTests
{
    private const string PasswordHash = "TEST-PASSWORD-HASH";

    [Fact]
    public void Create_ValidData_InitializesUser()
    {
        // Act
        var user = User.Create("  alice  ", PasswordHash);

        // Assert
        Assert.NotEqual(Guid.Empty, user.Id);
        Assert.Equal("alice", user.Login);
        Assert.Equal(PasswordHash, user.PasswordHash);
        Assert.Equal(UserRole.User, user.Role);
        Assert.Empty(user.Bookings);
    }

    [Fact]
    public void Create_UpperCaseLogin_IsNormalizedToLowerCase()
    {
        // Act
        var user = User.Create("Alice", PasswordHash);

        // Assert
        Assert.Equal("alice", user.Login);
    }

    [Fact]
    public void NormalizeLogin_TrimsAndLowercases()
    {
        // Act & Assert
        Assert.Equal("alice", User.NormalizeLogin("  Alice  "));
        Assert.Equal(string.Empty, User.NormalizeLogin(null));
    }

    [Fact]
    public void Create_ExplicitAdminRole_SetsRole()
    {
        // Act
        var user = User.Create("admin", PasswordHash, UserRole.Admin);

        // Assert
        Assert.Equal(UserRole.Admin, user.Role);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_EmptyLogin_Throws(string login)
    {
        // Act & Assert
        Assert.Throws<UserValidationException>(() => User.Create(login, PasswordHash));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("this-login-is-definitely-longer-than-fifty-characters-limit")]
    public void Create_LoginOutOfRange_Throws(string login)
    {
        // Act & Assert
        Assert.Throws<UserValidationException>(() => User.Create(login, PasswordHash));
    }

    [Fact]
    public void Create_EmptyPasswordHash_Throws()
    {
        // Act & Assert
        Assert.Throws<UserValidationException>(() => User.Create("alice", " "));
    }

    [Fact]
    public void Create_UndefinedRole_Throws()
    {
        // Act & Assert
        Assert.Throws<UserValidationException>(
            () => User.Create("alice", PasswordHash, (UserRole)999));
    }
}

using Microsoft.Extensions.DependencyInjection;
using MiddleCsharp.Application.Abstractions.Persistence;
using MiddleCsharp.Application.DTOs;
using MiddleCsharp.Application.Services;
using MiddleCsharp.Domain.Enums;
using MiddleCsharp.Domain.Exceptions;
using MiddleCsharp.Infrastructure.Persistence;
using MiddleCsharp.Infrastructure.Security;

namespace MiddleCsharp.Tests.Services;

public class UserServiceTests : IDisposable
{
    private readonly TestApplication _app = new();

    private IUserService UserService => _app.Get<IUserService>();
    private IUserRepository Users => _app.Get<IUserRepository>();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task RegisterAsync_NewUser_StoresHashedPasswordAndDefaultRole()
    {
        // Act
        await UserService.RegisterAsync(new RegisterRequest
        {
            Login = "alice",
            Password = "secret123"
        });

        // Assert
        var stored = await Users.GetByLoginAsync("alice");
        Assert.NotNull(stored);
        Assert.Equal(UserRole.User, stored.Role);
        Assert.NotEqual("secret123", stored.PasswordHash);
        Assert.Equal(new Sha256PasswordHasher().Hash("secret123"), stored.PasswordHash);
    }

    [Fact]
    public async Task RegisterAsync_ExplicitAdminRole_StoresAdmin()
    {
        // Act
        await UserService.RegisterAsync(new RegisterRequest
        {
            Login = "root",
            Password = "secret123",
            Role = UserRole.Admin
        });

        // Assert
        var stored = await Users.GetByLoginAsync("root");
        Assert.NotNull(stored);
        Assert.Equal(UserRole.Admin, stored.Role);
    }

    [Fact]
    public async Task RegisterAsync_TrimsLogin()
    {
        // Act
        await UserService.RegisterAsync(new RegisterRequest
        {
            Login = "  alice  ",
            Password = "secret123"
        });

        // Assert
        Assert.NotNull(await Users.GetByLoginAsync("alice"));
    }

    [Fact]
    public async Task RegisterAsync_DuplicateLogin_ThrowsValidation()
    {
        // Arrange
        var request = new RegisterRequest { Login = "alice", Password = "secret123" };
        await UserService.RegisterAsync(request);

        // Act
        var exception = await Assert.ThrowsAsync<UserValidationException>(
            () => UserService.RegisterAsync(request));

        // Assert
        Assert.Equal("Login is already taken.", exception.Message);
    }

    [Fact]
    public async Task RegisterAsync_ShortLogin_ThrowsValidation()
    {
        // Act & Assert
        await Assert.ThrowsAsync<UserValidationException>(
            () => UserService.RegisterAsync(new RegisterRequest
            {
                Login = "ab",
                Password = "secret123"
            }));
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_ReturnsToken()
    {
        // Arrange
        await UserService.RegisterAsync(new RegisterRequest
        {
            Login = "alice",
            Password = "secret123"
        });
        var user = await Users.GetByLoginAsync("alice");
        Assert.NotNull(user);

        // Act
        var response = await UserService.LoginAsync(new LoginRequest
        {
            Login = "alice",
            Password = "secret123"
        });

        // Assert
        Assert.Equal($"stub-token-{user.Id}", response.AccessToken);
        Assert.Equal("Bearer", response.TokenType);
        Assert.Equal(StubTokenGenerator.ExpiresAt, response.ExpiresAt);
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ThrowsGenericValidation()
    {
        // Arrange
        await UserService.RegisterAsync(new RegisterRequest
        {
            Login = "alice",
            Password = "secret123"
        });

        // Act
        var exception = await Assert.ThrowsAsync<UserValidationException>(
            () => UserService.LoginAsync(new LoginRequest
            {
                Login = "alice",
                Password = "wrong-password"
            }));

        // Assert
        Assert.Equal("Invalid login or password.", exception.Message);
    }

    [Fact]
    public async Task LoginAsync_UnknownLogin_ThrowsSameGenericMessage()
    {
        // Act
        var exception = await Assert.ThrowsAsync<UserValidationException>(
            () => UserService.LoginAsync(new LoginRequest
            {
                Login = "unknown",
                Password = "secret123"
            }));

        // Assert
        Assert.Equal("Invalid login or password.", exception.Message);
    }
}

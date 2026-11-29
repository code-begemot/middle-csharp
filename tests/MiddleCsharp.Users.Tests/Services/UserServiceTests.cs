using Microsoft.Extensions.DependencyInjection;
using MiddleCsharp.Users.Application.Abstractions.Persistence;
using MiddleCsharp.Users.Application.DTOs;
using MiddleCsharp.Users.Application.Exceptions;
using MiddleCsharp.Users.Application.Services;
using MiddleCsharp.Users.Domain.Enums;
using MiddleCsharp.Users.Domain.Exceptions;
using MiddleCsharp.Users.Infrastructure.Security;

namespace MiddleCsharp.Users.Tests.Services;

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
        Assert.True(new Pbkdf2PasswordHasher().Verify("secret123", stored.PasswordHash));
    }

    [Fact]
    public async Task RegisterAsync_AdminRoleInRequest_CreatesAdmin()
    {
        // Act
        await UserService.RegisterAsync(new RegisterRequest
        {
            Login = "admin",
            Password = "secret123",
            Role = UserRole.Admin
        });

        // Assert
        var stored = await Users.GetByLoginAsync("admin");
        Assert.NotNull(stored);
        Assert.Equal(UserRole.Admin, stored.Role);
    }

    [Fact]
    public async Task RegisterAsync_TrimsAndLowercasesLogin()
    {
        // Act
        await UserService.RegisterAsync(new RegisterRequest
        {
            Login = "  Alice  ",
            Password = "secret123"
        });

        // Assert
        Assert.NotNull(await Users.GetByLoginAsync("alice"));
        Assert.Null(await Users.GetByLoginAsync("Alice"));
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
    public async Task RegisterAsync_LoginTakenBetweenCheckAndInsert_ThrowsValidation()
    {
        // Arrange
        using var app = new TestApplication(
            configureServices: services =>
                services.AddScoped<IUnitOfWork>(_ => new DuplicateKeyUnitOfWork("IX_users_login")));

        // Act
        var exception = await Assert.ThrowsAsync<UserValidationException>(
            () => app.Get<IUserService>().RegisterAsync(new RegisterRequest
            {
                Login = "alice",
                Password = "secret123"
            }));

        // Assert
        Assert.Equal("Login is already taken.", exception.Message);
    }

    [Fact]
    public async Task RegisterAsync_OtherUniqueViolation_Rethrows()
    {
        // Arrange
        using var app = new TestApplication(
            configureServices: services =>
                services.AddScoped<IUnitOfWork>(_ => new DuplicateKeyUnitOfWork("IX_other")));

        // Act & Assert
        await Assert.ThrowsAsync<DuplicateKeyException>(
            () => app.Get<IUserService>().RegisterAsync(new RegisterRequest
            {
                Login = "alice",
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
    public async Task LoginAsync_UpperCaseLogin_ReturnsToken()
    {
        // Arrange
        await UserService.RegisterAsync(new RegisterRequest
        {
            Login = "alice",
            Password = "secret123"
        });

        // Act
        var response = await UserService.LoginAsync(new LoginRequest
        {
            Login = "  ALICE  ",
            Password = "secret123"
        });

        // Assert
        Assert.False(string.IsNullOrWhiteSpace(response.AccessToken));
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ThrowsGenericCredentialsError()
    {
        // Arrange
        await UserService.RegisterAsync(new RegisterRequest
        {
            Login = "alice",
            Password = "secret123"
        });

        // Act
        var exception = await Assert.ThrowsAsync<InvalidCredentialsException>(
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
        var exception = await Assert.ThrowsAsync<InvalidCredentialsException>(
            () => UserService.LoginAsync(new LoginRequest
            {
                Login = "unknown",
                Password = "secret123"
            }));

        // Assert
        Assert.Equal("Invalid login or password.", exception.Message);
    }

    private sealed class DuplicateKeyUnitOfWork : IUnitOfWork
    {
        private readonly string _constraintName;

        public DuplicateKeyUnitOfWork(string constraintName)
        {
            _constraintName = constraintName;
        }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<int>(new DuplicateKeyException(_constraintName));

        public void ClearChanges()
        {
        }
    }
}

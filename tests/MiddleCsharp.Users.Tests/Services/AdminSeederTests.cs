using Microsoft.Extensions.DependencyInjection;
using MiddleCsharp.Users.Application.Abstractions.Persistence;
using MiddleCsharp.Users.Application.Exceptions;
using MiddleCsharp.Users.Application.Options;
using MiddleCsharp.Users.Application.Services;
using MiddleCsharp.Users.Domain.Enums;
using MiddleCsharp.Users.Infrastructure.Security;

namespace MiddleCsharp.Users.Tests.Services;

public class AdminSeederTests
{
    private const string SeedLogin = "admin";
    private const string SeedPassword = "test-only-seed-password";

    [Fact]
    public async Task SeedAsync_Configured_CreatesAdminWithHashedPassword()
    {
        // Arrange
        using var app = CreateApplication(CreateOptions());

        // Act
        await app.Get<AdminSeeder>().SeedAsync();

        // Assert
        var stored = await app.Get<IUserRepository>().GetByLoginAsync(SeedLogin);
        Assert.NotNull(stored);
        Assert.Equal(UserRole.Admin, stored.Role);
        Assert.NotEqual(SeedPassword, stored.PasswordHash);
        Assert.True(new Pbkdf2PasswordHasher().Verify(SeedPassword, stored.PasswordHash));
    }

    [Fact]
    public async Task SeedAsync_AdminAlreadyExists_SkipsSeeding()
    {
        // Arrange
        using var app = CreateApplication(CreateOptions());
        await app.CreateUserAsync(UserRole.Admin, login: "root-admin");

        // Act
        await app.Get<AdminSeeder>().SeedAsync();

        // Assert
        var users = app.Get<IUserRepository>();
        Assert.Null(await users.GetByLoginAsync(SeedLogin));
        Assert.True(await users.AnyAdminAsync());
    }

    [Fact]
    public async Task SeedAsync_NotConfigured_DoesNothing()
    {
        // Arrange
        using var app = CreateApplication(new AdminSeedOptions());

        // Act
        await app.Get<AdminSeeder>().SeedAsync();

        // Assert
        Assert.False(await app.Get<IUserRepository>().AnyAdminAsync());
    }

    [Fact]
    public async Task SeedAsync_LoginWithoutPassword_SkipsSeeding()
    {
        // Arrange
        using var app = CreateApplication(new AdminSeedOptions { Login = SeedLogin });

        // Act
        await app.Get<AdminSeeder>().SeedAsync();

        // Assert
        Assert.Null(await app.Get<IUserRepository>().GetByLoginAsync(SeedLogin));
        Assert.False(await app.Get<IUserRepository>().AnyAdminAsync());
    }

    [Fact]
    public async Task SeedAsync_LoginTakenByRegularUser_DoesNotPromoteOrDuplicate()
    {
        // Arrange
        using var app = CreateApplication(CreateOptions());
        await app.CreateUserAsync(UserRole.User, login: SeedLogin);

        // Act
        await app.Get<AdminSeeder>().SeedAsync();

        // Assert
        var stored = await app.Get<IUserRepository>().GetByLoginAsync(SeedLogin);
        Assert.NotNull(stored);
        Assert.Equal(UserRole.User, stored.Role);
        Assert.False(await app.Get<IUserRepository>().AnyAdminAsync());
    }

    [Fact]
    public async Task SeedAsync_ConcurrentInstanceCreatedAdmin_DoesNotThrow()
    {
        // Arrange
        using var app = CreateApplication(
            CreateOptions(),
            services => services.AddScoped<IUnitOfWork>(_ => new DuplicateUnitOfWork()));

        // Act
        var exception = await Record.ExceptionAsync(() => app.Get<AdminSeeder>().SeedAsync());

        // Assert
        Assert.Null(exception);
    }

    private static TestApplication CreateApplication(
        AdminSeedOptions options,
        Action<IServiceCollection>? configureServices = null) =>
        new(adminSeed: options, configureServices: configureServices);

    private static AdminSeedOptions CreateOptions() =>
        new()
        {
            Login = SeedLogin,
            Password = SeedPassword
        };

    private sealed class DuplicateUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<int>(new DuplicateKeyException("IX_users_login"));

        public void ClearChanges()
        {
        }
    }
}

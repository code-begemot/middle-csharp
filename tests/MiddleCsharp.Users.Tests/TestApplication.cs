using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiddleCsharp.Users.Application.Abstractions.Persistence;
using MiddleCsharp.Users.Application.Abstractions.Security;
using MiddleCsharp.Users.Application.Options;
using MiddleCsharp.Users.Application.Services;
using MiddleCsharp.Users.Domain.Entities;
using MiddleCsharp.Users.Domain.Enums;
using MiddleCsharp.Users.Infrastructure.Persistence;
using MiddleCsharp.Users.Infrastructure.Persistence.Repositories;
using MiddleCsharp.Users.Infrastructure.Security;

namespace MiddleCsharp.Users.Tests;

internal sealed class TestApplication : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly IServiceScope _scope;

    public TestApplication(
        TimeProvider? timeProvider = null,
        AdminSeedOptions? adminSeed = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var databaseName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDbContext<UsersDbContext>(options =>
            options.UseInMemoryDatabase(databaseName));
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<AdminSeeder>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITokenGenerator, StubTokenGenerator>();
        services.AddSingleton<IOptions<AdminSeedOptions>>(
            Options.Create(adminSeed ?? new AdminSeedOptions()));
        services.AddSingleton(timeProvider ?? TimeProvider.System);

        configureServices?.Invoke(services);

        _serviceProvider = services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true
            });

        _scope = _serviceProvider.CreateScope();
    }

    public IServiceProvider Services => _scope.ServiceProvider;

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    public IServiceScope CreateScope() => _serviceProvider.CreateScope();

    public async Task<User> CreateUserAsync(
        UserRole role = UserRole.User,
        string? login = null)
    {
        using var scope = _serviceProvider.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var user = User.Create(login ?? $"user-{Guid.NewGuid():N}", "TEST-PASSWORD-HASH", role);

        await users.AddAsync(user);
        await unitOfWork.SaveChangesAsync();

        return user;
    }

    public void Dispose()
    {
        _scope.Dispose();
        _serviceProvider.Dispose();
    }
}

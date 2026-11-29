using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MiddleCsharp.Application.Abstractions.Persistence;
using MiddleCsharp.Application.Abstractions.Security;
using MiddleCsharp.Application.Concurrency;
using MiddleCsharp.Application.Options;
using MiddleCsharp.Application.Processing;
using MiddleCsharp.Application.Services;
using MiddleCsharp.Domain.Entities;
using MiddleCsharp.Domain.Enums;
using MiddleCsharp.Infrastructure.Persistence;
using MiddleCsharp.Infrastructure.Persistence.Repositories;
using MiddleCsharp.Infrastructure.Security;

namespace MiddleCsharp.Tests;

internal sealed class TestApplication : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly IServiceScope _scope;

    public TestApplication(
        TimeProvider? timeProvider = null,
        Action<DbContextOptionsBuilder>? configureDb = null,
        int maxActiveBookingsPerUser = BookingOptions.DefaultMaxActiveBookingsPerUser,
        AdminSeedOptions? adminSeed = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var databaseName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseInMemoryDatabase(databaseName);
            configureDb?.Invoke(options);
        });
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IBookingRepository, BookingRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<AdminSeeder>();
        services.AddScoped<BookingProcessor>();
        services.AddSingleton<ISeatReservationLock, SeatReservationLock>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITokenGenerator, StubTokenGenerator>();
        services.AddSingleton<IOptions<BookingOptions>>(
            Options.Create(new BookingOptions
            {
                MaxActiveBookingsPerUser = maxActiveBookingsPerUser
            }));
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

    public IServiceScopeFactory ScopeFactory => _serviceProvider.GetRequiredService<IServiceScopeFactory>();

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

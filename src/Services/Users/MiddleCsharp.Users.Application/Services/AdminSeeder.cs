using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiddleCsharp.Users.Application.Abstractions.Persistence;
using MiddleCsharp.Users.Application.Abstractions.Security;
using MiddleCsharp.Users.Application.Exceptions;
using MiddleCsharp.Users.Application.Options;
using MiddleCsharp.Users.Domain.Entities;
using MiddleCsharp.Users.Domain.Enums;

namespace MiddleCsharp.Users.Application.Services;

/// <summary>
/// Creates the first administrator from configuration. The seed is off unless both
/// AdminSeed:Login and AdminSeed:Password are provided, and it never touches the
/// database once an administrator exists.
/// </summary>
internal sealed class AdminSeeder
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly AdminSeedOptions _options;
    private readonly ILogger<AdminSeeder> _logger;

    public AdminSeeder(
        IUserRepository users,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        IOptions<AdminSeedOptions> options,
        ILogger<AdminSeeder> logger)
    {
        _users = users;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            if (!string.IsNullOrWhiteSpace(_options.Login))
            {
                _logger.LogWarning(
                    "AdminSeed:Password is not set; the API starts without an administrator");
            }
            else
            {
                _logger.LogDebug("Admin seed is not configured; skipping");
            }

            return;
        }

        if (await _users.AnyAdminAsync(cancellationToken))
        {
            _logger.LogInformation("An administrator already exists; admin seed skipped");
            return;
        }

        var login = User.NormalizeLogin(_options.Login);

        if (await _users.GetByLoginAsync(login, cancellationToken) is not null)
        {
            _logger.LogWarning(
                "Login {Login} is already taken by a non-admin; admin seed skipped",
                login);
            return;
        }

        var user = User.Create(login, _passwordHasher.Hash(_options.Password), UserRole.Admin);
        await _users.AddAsync(user, cancellationToken);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Seeded administrator {Login}", login);
        }
        catch (DuplicateKeyException)
        {
            _logger.LogInformation(
                "Administrator was created by another instance; admin seed skipped");
        }
    }
}

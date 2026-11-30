using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MiddleCsharp.Users.Application.Options;
using MiddleCsharp.Users.Application.Services;
using MiddleCsharp.Users.Domain.Entities;

namespace MiddleCsharp.Users.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<IUserService, UserService>();
        services.AddScoped<AdminSeeder>();

        services
            .AddOptions<AdminSeedOptions>()
            .Bind(configuration.GetSection(AdminSeedOptions.SectionName))
            .Validate(
                options => string.IsNullOrWhiteSpace(options.Password) ||
                           !string.IsNullOrWhiteSpace(options.Login),
                "AdminSeed:Login must be set when AdminSeed:Password is provided.")
            .Validate(
                options => !options.IsConfigured ||
                           options.Login.Trim().Length >= UserConstraints.LoginMinLength,
                $"AdminSeed:Login must be at least {UserConstraints.LoginMinLength} characters long.")
            .Validate(
                options => !options.IsConfigured ||
                           options.Login.Trim().Length <= UserConstraints.LoginMaxLength,
                $"AdminSeed:Login must be at most {UserConstraints.LoginMaxLength} characters long.")
            .Validate(
                options => !options.IsConfigured ||
                           options.Password.Length >= AdminSeedOptions.PasswordMinLength,
                $"AdminSeed:Password must be at least {AdminSeedOptions.PasswordMinLength} characters long.")
            .ValidateOnStart();

        return services;
    }

    /// <summary>
    /// Creates the first administrator from configuration after the database schema
    /// is ready. Safe to call on every start: it does nothing once an administrator exists.
    /// </summary>
    public static async Task SeedAdminAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AdminSeeder>().SeedAsync();
    }
}

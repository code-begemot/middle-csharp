using MiddleCsharp.Domain.Enums;
using MiddleCsharp.Domain.Exceptions;

namespace MiddleCsharp.Domain.Entities;

public class User
{
    public Guid Id { get; private set; }
    public string Login { get; private set; } = null!;
    public string PasswordHash { get; private set; } = null!;
    public UserRole Role { get; private set; }
    public ICollection<Booking> Bookings { get; private set; } = new List<Booking>();

    private User()
    {
    }

    public static string NormalizeLogin(string? login) =>
        login?.Trim().ToLowerInvariant() ?? string.Empty;

    public static User Create(string login, string passwordHash, UserRole role = UserRole.User)
    {
        var normalizedLogin = NormalizeLogin(login);

        if (normalizedLogin.Length == 0)
        {
            throw new UserValidationException("Login is required.");
        }

        if (normalizedLogin.Length < UserConstraints.LoginMinLength ||
            normalizedLogin.Length > UserConstraints.LoginMaxLength)
        {
            throw new UserValidationException(
                $"Login must be between {UserConstraints.LoginMinLength} and {UserConstraints.LoginMaxLength} characters long.");
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new UserValidationException("Password hash is required.");
        }

        if (!Enum.IsDefined(role))
        {
            throw new UserValidationException("Role is invalid.");
        }

        return new User
        {
            Id = Guid.NewGuid(),
            Login = normalizedLogin,
            PasswordHash = passwordHash,
            Role = role
        };
    }
}

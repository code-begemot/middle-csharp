using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MiddleCsharp.Users.Application.Abstractions.Security;

namespace MiddleCsharp.Users.Infrastructure.Security;

/// <summary>
/// PBKDF2-HMAC-SHA256 with a per-password salt. The stored value is
/// <c>pbkdf2-sha256$iterations$base64(salt)$base64(key)</c> so the work factor
/// can be raised later without a schema change.
/// </summary>
internal sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Prefix = "pbkdf2-sha256";
    private const int DefaultIterations = 100_000;
    private const int MaxSupportedIterations = 1_000_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const char Separator = '$';

    private readonly int _iterations;

    public Pbkdf2PasswordHasher()
        : this(DefaultIterations)
    {
    }

    internal Pbkdf2PasswordHasher(int iterations)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);
        _iterations = iterations;
        DecoyHash = Hash(Guid.NewGuid().ToString("N"));
    }

    public string DecoyHash { get; }

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = DeriveKey(password, salt, _iterations, KeySize);

        return string.Join(
            Separator,
            Prefix,
            _iterations.ToString(CultureInfo.InvariantCulture),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(key));
    }

    public bool Verify(string password, string passwordHash)
    {
        if (password is null || string.IsNullOrEmpty(passwordHash))
        {
            return false;
        }

        if (!TryParse(passwordHash, out var iterations, out var salt, out var expectedKey))
        {
            return false;
        }

        var actualKey = DeriveKey(password, salt, iterations, expectedKey.Length);

        return CryptographicOperations.FixedTimeEquals(actualKey, expectedKey);
    }

    private static byte[] DeriveKey(string password, byte[] salt, int iterations, int keySize) =>
        Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            keySize);

    private static bool TryParse(
        string passwordHash,
        out int iterations,
        out byte[] salt,
        out byte[] key)
    {
        iterations = 0;
        salt = [];
        key = [];

        var parts = passwordHash.Split(Separator);

        if (parts.Length != 4 || !string.Equals(parts[0], Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(
                parts[1],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out iterations) ||
            iterations <= 0 ||
            iterations > MaxSupportedIterations)
        {
            return false;
        }

        try
        {
            salt = Convert.FromBase64String(parts[2]);
            key = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        return salt.Length > 0 && key.Length > 0;
    }
}

namespace MiddleCsharp.Users.Application.Abstractions.Security;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string passwordHash);

    /// <summary>
    /// A valid hash of a random throwaway password. Verifying against it keeps
    /// the response time of a failed login constant when the user does not exist.
    /// </summary>
    string DecoyHash { get; }
}

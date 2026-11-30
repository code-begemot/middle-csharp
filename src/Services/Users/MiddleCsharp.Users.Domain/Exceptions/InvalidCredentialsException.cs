namespace MiddleCsharp.Users.Domain.Exceptions;

/// <summary>
/// Thrown when a login attempt fails. The message is intentionally the same for
/// an unknown login and a wrong password so the response cannot be used to
/// enumerate users.
/// </summary>
public sealed class InvalidCredentialsException : Exception
{
    public InvalidCredentialsException()
        : base("Invalid login or password.")
    {
    }
}

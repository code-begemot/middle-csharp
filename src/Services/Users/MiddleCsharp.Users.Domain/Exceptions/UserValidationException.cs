namespace MiddleCsharp.Users.Domain.Exceptions;

public sealed class UserValidationException : Exception
{
    public UserValidationException(string message)
        : base(message)
    {
    }
}

namespace MiddleCsharp.Events.Application.Exceptions;

public sealed class DuplicateKeyException : Exception
{
    public DuplicateKeyException(string? constraintName)
        : base("A record with the same key already exists.")
    {
        ConstraintName = constraintName;
    }

    public string? ConstraintName { get; }
}

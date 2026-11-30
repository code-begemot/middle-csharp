namespace MiddleCsharp.Users.Application.Exceptions;

/// <summary>
/// Raised by the persistence layer when a write violates a unique constraint.
/// Application code catches it without depending on EF Core or Npgsql.
/// </summary>
public sealed class DuplicateKeyException : Exception
{
    public DuplicateKeyException(string? constraintName)
        : base("A record with the same unique value already exists.")
    {
        ConstraintName = constraintName;
    }

    public string? ConstraintName { get; }
}

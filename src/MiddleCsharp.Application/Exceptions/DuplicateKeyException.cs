namespace MiddleCsharp.Application.Exceptions;

/// <summary>
/// Raised by the persistence layer when a write violates a unique constraint.
/// Application code catches it without depending on EF Core or Npgsql.
/// </summary>
public sealed class DuplicateKeyException : Exception
{
    public DuplicateKeyException(string? constraintName)
        : base($"Unique constraint '{constraintName ?? "<unknown>"}' was violated.")
    {
        ConstraintName = constraintName;
    }

    public string? ConstraintName { get; }
}

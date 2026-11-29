using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Users.Application.Abstractions.Persistence;
using MiddleCsharp.Users.Application.Exceptions;
using Npgsql;

namespace MiddleCsharp.Users.Infrastructure.Persistence;

internal sealed class UnitOfWork : IUnitOfWork
{
    private readonly UsersDbContext _context;

    public UnitOfWork(UsersDbContext context)
    {
        _context = context;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (GetUniqueConstraint(exception) is { } constraint)
        {
            throw new DuplicateKeyException(constraint);
        }
    }

    public void ClearChanges() => _context.ChangeTracker.Clear();

    private static string? GetUniqueConstraint(DbUpdateException exception) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        } postgres
            ? postgres.ConstraintName
            : null;
}

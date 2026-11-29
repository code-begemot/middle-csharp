using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Application.Exceptions;
using Npgsql;

namespace MiddleCsharp.Events.Infrastructure.Persistence;

internal sealed class UnitOfWork : IUnitOfWork
{
    private readonly EventsDbContext _context;

    public UnitOfWork(EventsDbContext context)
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

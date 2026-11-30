using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Application.Exceptions;
using Npgsql;

namespace MiddleCsharp.Bookings.Infrastructure.Persistence;

internal sealed class UnitOfWork : IUnitOfWork
{
    private readonly BookingsDbContext _context;

    public UnitOfWork(BookingsDbContext context)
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

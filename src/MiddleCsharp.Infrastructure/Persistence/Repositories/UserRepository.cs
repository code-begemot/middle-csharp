using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Application.Abstractions.Persistence;
using MiddleCsharp.Domain.Entities;
using MiddleCsharp.Domain.Enums;

namespace MiddleCsharp.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository : IUserRepository
{
    private readonly AppDbContext _context;

    public UserRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<User?> GetByLoginAsync(
        string login,
        CancellationToken cancellationToken = default) =>
        await _context.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(stored => stored.Login == login, cancellationToken);

    public Task<bool> AnyAdminAsync(CancellationToken cancellationToken = default) =>
        _context.Users
            .AsNoTracking()
            .AnyAsync(stored => stored.Role == UserRole.Admin, cancellationToken);

    public async Task AddAsync(User user, CancellationToken cancellationToken = default)
    {
        await _context.Users.AddAsync(user, cancellationToken);
    }
}

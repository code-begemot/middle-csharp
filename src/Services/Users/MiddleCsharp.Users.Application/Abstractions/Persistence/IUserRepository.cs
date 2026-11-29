using MiddleCsharp.Users.Domain.Entities;

namespace MiddleCsharp.Users.Application.Abstractions.Persistence;

public interface IUserRepository
{
    Task<User?> GetByLoginAsync(string login, CancellationToken cancellationToken = default);

    Task<bool> AnyAdminAsync(CancellationToken cancellationToken = default);

    Task AddAsync(User user, CancellationToken cancellationToken = default);
}

using MiddleCsharp.Users.Application.DTOs;

namespace MiddleCsharp.Users.Application.Services;

public interface IUserService
{
    Task RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
}

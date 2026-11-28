using MiddleCsharp.Application.Abstractions.Persistence;
using MiddleCsharp.Application.Abstractions.Security;
using MiddleCsharp.Application.DTOs;
using MiddleCsharp.Domain.Entities;
using MiddleCsharp.Domain.Enums;
using MiddleCsharp.Domain.Exceptions;

namespace MiddleCsharp.Application.Services;

internal sealed class UserService : IUserService
{
    private const string InvalidCredentialsMessage = "Invalid login or password.";

    private readonly IUserRepository _users;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenGenerator _tokenGenerator;

    public UserService(
        IUserRepository users,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        ITokenGenerator tokenGenerator)
    {
        _users = users;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _tokenGenerator = tokenGenerator;
    }

    public async Task RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        var login = request.Login.Trim();

        if (await _users.GetByLoginAsync(login, cancellationToken) is not null)
        {
            throw new UserValidationException("Login is already taken.");
        }

        var passwordHash = _passwordHasher.Hash(request.Password);
        var user = User.Create(login, passwordHash, request.Role ?? UserRole.User);

        await _users.AddAsync(user, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<LoginResponse> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _users.GetByLoginAsync(request.Login.Trim(), cancellationToken);

        if (user is null || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            throw new UserValidationException(InvalidCredentialsMessage);
        }

        var token = _tokenGenerator.Generate(user);

        return new LoginResponse
        {
            AccessToken = token.AccessToken,
            ExpiresAt = token.ExpiresAt
        };
    }
}

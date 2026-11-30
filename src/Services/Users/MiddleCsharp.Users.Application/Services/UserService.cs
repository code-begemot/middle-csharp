using MiddleCsharp.Users.Application.Abstractions.Persistence;
using MiddleCsharp.Users.Application.Abstractions.Security;
using MiddleCsharp.Users.Application.DTOs;
using MiddleCsharp.Users.Application.Exceptions;
using MiddleCsharp.Users.Domain.Entities;
using MiddleCsharp.Users.Domain.Exceptions;

namespace MiddleCsharp.Users.Application.Services;

internal sealed class UserService : IUserService
{
    private const string LoginAlreadyTakenMessage = "Login is already taken.";
    private const string LoginUniqueIndex = "IX_users_login";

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
        var login = User.NormalizeLogin(request.Login);

        if (await _users.GetByLoginAsync(login, cancellationToken) is not null)
        {
            throw new UserValidationException(LoginAlreadyTakenMessage);
        }

        var passwordHash = _passwordHasher.Hash(request.Password);

        // Registration always creates a regular user: the role is not taken from the
        // request, otherwise anyone could grant themselves Admin.
        var user = User.Create(login, passwordHash);

        await _users.AddAsync(user, cancellationToken);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateKeyException exception) when (exception.ConstraintName is null or LoginUniqueIndex)
        {
            // Another request registered the same login between the check and the insert.
            throw new UserValidationException(LoginAlreadyTakenMessage);
        }
    }

    public async Task<LoginResponse> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _users.GetByLoginAsync(User.NormalizeLogin(request.Login), cancellationToken);

        // Verify runs even for an unknown login: the decoy hash keeps the response
        // time the same and does not reveal whether the user exists.
        var passwordHash = user?.PasswordHash ?? _passwordHasher.DecoyHash;
        var passwordMatches = _passwordHasher.Verify(request.Password, passwordHash);

        if (user is null || !passwordMatches)
        {
            throw new InvalidCredentialsException();
        }

        var token = _tokenGenerator.Generate(user);

        return new LoginResponse
        {
            AccessToken = token.AccessToken,
            ExpiresAt = token.ExpiresAt
        };
    }
}

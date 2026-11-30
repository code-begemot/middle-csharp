using MiddleCsharp.Users.Application.Abstractions.Security;
using MiddleCsharp.Users.Application.DTOs;
using MiddleCsharp.Users.Domain.Entities;

namespace MiddleCsharp.Users.Tests;

internal sealed class StubTokenGenerator : ITokenGenerator
{
    public static readonly DateTime ExpiresAt =
        new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public AuthToken Generate(User user) =>
        new($"stub-token-{user.Id}", ExpiresAt);
}

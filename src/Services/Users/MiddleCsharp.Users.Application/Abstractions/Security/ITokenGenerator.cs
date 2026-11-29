using MiddleCsharp.Users.Application.DTOs;
using MiddleCsharp.Users.Domain.Entities;

namespace MiddleCsharp.Users.Application.Abstractions.Security;

public interface ITokenGenerator
{
    AuthToken Generate(User user);
}

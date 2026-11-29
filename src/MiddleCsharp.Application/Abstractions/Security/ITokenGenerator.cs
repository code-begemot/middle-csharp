using MiddleCsharp.Application.DTOs;
using MiddleCsharp.Domain.Entities;

namespace MiddleCsharp.Application.Abstractions.Security;

public interface ITokenGenerator
{
    AuthToken Generate(User user);
}

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace MiddleCsharp.Bookings.Tests.Hosting;

internal static class TestJwt
{
    public const string Secret = "bookings-tests-jwt-secret-at-least-32-characters";
    public const string Issuer = "MiddleCsharp";
    public const string Audience = "MiddleCsharp.Client";

    public static string Create(Guid userId, string role = "User")
    {
        var now = DateTime.UtcNow;
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: Issuer,
            audience: Audience,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(JwtRegisteredClaimNames.Name, $"user-{userId:N}"),
                new Claim("role", role)
            ],
            notBefore: now,
            expires: now.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

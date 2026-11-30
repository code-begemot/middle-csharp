using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MiddleCsharp.Users.Application.Options;
using MiddleCsharp.Users.Domain.Entities;
using MiddleCsharp.Users.Domain.Enums;
using MiddleCsharp.Users.Infrastructure.Security;

namespace MiddleCsharp.Users.Tests.Security;

public class JwtTokenGeneratorTests
{
    private static readonly JwtOptions Options = new()
    {
        Secret = "test-secret-key-with-at-least-thirty-two-characters",
        Issuer = "MiddleCsharp.Users.Tests",
        Audience = "MiddleCsharp.Users.Tests.Client",
        LifetimeMinutes = 60
    };

    private static readonly DateTimeOffset Now =
        new(2025, 1, 10, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Generate_ReturnsSignedTokenWithExpectedClaimsAndExpiry()
    {
        // Arrange
        var user = User.Create("alice", "hash", UserRole.Admin);
        var generator = new JwtTokenGenerator(
            Microsoft.Extensions.Options.Options.Create(Options),
            new FixedTimeProvider(Now));

        // Act
        var token = generator.Generate(user);

        // Assert
        Assert.Equal(Now.UtcDateTime.AddMinutes(Options.LifetimeMinutes), token.ExpiresAt);

        var handler = new JwtSecurityTokenHandler
        {
            MapInboundClaims = false
        };

        var principal = handler.ValidateToken(
            token.AccessToken,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = Options.Issuer,
                ValidateAudience = true,
                ValidAudience = Options.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(Options.Secret)),
                ValidateLifetime = false,
                NameClaimType = "name",
                RoleClaimType = "role"
            },
            out var validatedToken);

        var jwt = Assert.IsType<JwtSecurityToken>(validatedToken);

        Assert.Equal(Options.Issuer, jwt.Issuer);
        Assert.Equal(Options.Audience, jwt.Audiences.Single());
        Assert.Equal(user.Id.ToString(), principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
        Assert.Equal("alice", principal.FindFirst(JwtRegisteredClaimNames.Name)?.Value);
        Assert.Equal(nameof(UserRole.Admin), principal.FindFirst("role")?.Value);
        Assert.True(principal.IsInRole(nameof(UserRole.Admin)));
        Assert.Equal(Now.UtcDateTime.AddMinutes(Options.LifetimeMinutes), jwt.ValidTo);
    }

    [Fact]
    public void Generate_DifferentUsers_ProduceDifferentTokens()
    {
        // Arrange
        var generator = new JwtTokenGenerator(
            Microsoft.Extensions.Options.Options.Create(Options),
            new FixedTimeProvider(Now));

        // Act
        var first = generator.Generate(User.Create("alice", "hash"));
        var second = generator.Generate(User.Create("bob", "hash"));

        // Assert
        Assert.NotEqual(first.AccessToken, second.AccessToken);
    }
}

using MiddleCsharp.Infrastructure.Security;

namespace MiddleCsharp.Tests.Security;

public class Sha256PasswordHasherTests
{
    private readonly Sha256PasswordHasher _hasher = new();

    [Fact]
    public void Hash_ReturnsUppercaseSha256Hex()
    {
        // Act
        var hash = _hasher.Hash("password");

        // Assert
        Assert.Equal(
            "5E884898DA28047151D0E56F8DC6292773603D0D6AABBDD62A11EF721D1542D8",
            hash);
    }

    [Fact]
    public void Hash_SamePassword_IsDeterministic()
    {
        // Act & Assert
        Assert.Equal(_hasher.Hash("secret"), _hasher.Hash("secret"));
    }

    [Fact]
    public void Verify_MatchingPassword_ReturnsTrue()
    {
        // Arrange
        var hash = _hasher.Hash("secret");

        // Act & Assert
        Assert.True(_hasher.Verify("secret", hash));
    }

    [Theory]
    [InlineData("other")]
    [InlineData("Secret")]
    [InlineData("")]
    public void Verify_DifferentPassword_ReturnsFalse(string password)
    {
        // Arrange
        var hash = _hasher.Hash("secret");

        // Act & Assert
        Assert.False(_hasher.Verify(password, hash));
    }

    [Fact]
    public void Verify_EmptyHash_ReturnsFalse()
    {
        // Act & Assert
        Assert.False(_hasher.Verify("secret", string.Empty));
    }
}

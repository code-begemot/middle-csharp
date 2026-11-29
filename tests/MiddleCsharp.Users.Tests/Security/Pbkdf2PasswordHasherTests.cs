using MiddleCsharp.Users.Infrastructure.Security;

namespace MiddleCsharp.Users.Tests.Security;

public class Pbkdf2PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new(iterations: 1_000);

    [Fact]
    public void Hash_UsesVersionedPbkdf2Format()
    {
        // Act
        var hash = _hasher.Hash("secret");

        // Assert
        var parts = hash.Split('$');
        Assert.Equal(4, parts.Length);
        Assert.Equal("pbkdf2-sha256", parts[0]);
        Assert.Equal("1000", parts[1]);
        Assert.NotEmpty(parts[2]);
        Assert.NotEmpty(parts[3]);
    }

    [Fact]
    public void Hash_SamePassword_ProducesDifferentHashes()
    {
        // Act
        var first = _hasher.Hash("secret");
        var second = _hasher.Hash("secret");

        // Assert
        Assert.NotEqual(first, second);
        Assert.True(_hasher.Verify("secret", first));
        Assert.True(_hasher.Verify("secret", second));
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

    [Theory]
    [InlineData("")]
    [InlineData("LEGACY_USER_WITHOUT_PASSWORD")]
    [InlineData("5E884898DA28047151D0E56F8DC6292773603D0D6AABBDD62A11EF721D1542D8")]
    [InlineData("pbkdf2-sha256$not-a-number$c2FsdA==$a2V5")]
    [InlineData("pbkdf2-sha256$1000$not-base64$not-base64")]
    [InlineData("bcrypt$1000$c2FsdA==$a2V5")]
    public void Verify_UnsupportedHash_ReturnsFalse(string passwordHash)
    {
        // Act & Assert
        Assert.False(_hasher.Verify("secret", passwordHash));
    }

    [Fact]
    public void DecoyHash_IsAValidHashOfAnUnknownPassword()
    {
        // Act & Assert
        Assert.True(_hasher.Verify("secret", _hasher.DecoyHash) is false);
        Assert.StartsWith("pbkdf2-sha256$", _hasher.DecoyHash);
    }
}

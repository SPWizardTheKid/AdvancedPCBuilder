using AdvancedPCBuilder.Infrastructure;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// The PBKDF2 hasher from Infrastructure. Lives in Api.Tests because this is the test project that
/// references Infrastructure (Core.Tests references only Core). No database or HTTP needed.
/// </summary>
public class Pbkdf2PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void Hash_ThenVerifyWithSamePassword_ReturnsTrue()
    {
        string hash = _hasher.Hash("Demo123!");

        Assert.True(_hasher.Verify("Demo123!", hash));
    }

    [Fact]
    public void Verify_WrongPassword_ReturnsFalse()
    {
        string hash = _hasher.Hash("Demo123!");

        Assert.False(_hasher.Verify("demo123!", hash));
    }

    [Fact]
    public void Hash_SamePasswordTwice_GivesDifferentHashes_BecauseOfRandomSalt()
    {
        Assert.NotEqual(_hasher.Hash("Demo123!"), _hasher.Hash("Demo123!"));
    }

    [Fact]
    public void Hash_HasFormat_AlgorithmIterationsSaltHash_AndDoesNotContainThePassword()
    {
        string hash = _hasher.Hash("Demo123!");

        string[] parts = hash.Split('$');
        Assert.Equal(4, parts.Length);
        Assert.Equal("PBKDF2-SHA256", parts[0]);
        Assert.Equal("100000", parts[1]);
        Assert.Equal(16, Convert.FromBase64String(parts[2]).Length);
        Assert.Equal(32, Convert.FromBase64String(parts[3]).Length);
        Assert.DoesNotContain("Demo123!", hash);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Demo123!")]                                  // a plain-text password stored by mistake
    [InlineData("MD5$1$c2FsdA==$aGFzaA==")]                   // another algorithm
    [InlineData("PBKDF2-SHA256$abc$c2FsdA==$aGFzaA==")]       // iterations not a number
    [InlineData("PBKDF2-SHA256$100000$not-base64!$aGFzaA==")] // salt not Base64
    public void Verify_MalformedHash_ReturnsFalse_InsteadOfThrowing(string storedHash)
    {
        Assert.False(_hasher.Verify("Demo123!", storedHash));
    }
}

namespace AdvancedPCBuilder.Core.Application;

/// <summary>Creates and checks password hashes (port). The algorithm lives in Infrastructure.</summary>
public interface IPasswordHasher
{
    /// <summary>A new hash with a random salt; hashing the same password twice gives different strings.</summary>
    string Hash(string password);

    /// <summary>True when <paramref name="password"/> matches <paramref name="passwordHash"/>.</summary>
    bool Verify(string password, string passwordHash);
}

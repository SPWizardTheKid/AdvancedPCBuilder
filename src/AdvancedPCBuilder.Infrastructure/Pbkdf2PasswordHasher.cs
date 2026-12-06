using System.Security.Cryptography;
using AdvancedPCBuilder.Core.Application;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// PBKDF2 password hashing with the method built into .NET (no package, decision D13).
/// Stored format: "PBKDF2-SHA256$iterations$salt$hash" (salt and hash in Base64), e.g.
/// "PBKDF2-SHA256$100000$q1w2...==$Zx9...=". The iteration count is stored with the hash,
/// so it can be raised later without breaking existing passwords.
/// </summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Algorithm = "PBKDF2-SHA256";
    private const int Iterations = 100_000;
    private const int SaltBytes = 16;    // 128-bit random salt per password
    private const int HashBytes = 32;    // 256-bit result

    public string Hash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltBytes);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"{Algorithm}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public bool Verify(string password, string passwordHash)
    {
        string[] parts = passwordHash.Split('$');
        if (parts.Length != 4 || parts[0] != Algorithm || !int.TryParse(parts[1], out int iterations) || iterations <= 0)
        {
            return false;   // not a hash this class produced
        }

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expected = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        byte[] actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        // Compares all bytes every time, so the response time does not reveal how many bytes matched.
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

using AdvancedPCBuilder.Core.Application;

namespace AdvancedPCBuilder.Core.Tests.Fixtures;

/// <summary>
/// Readable fake: the "hash" of "x" is "hashed:x". Counts calls to <see cref="Hash"/> so a test can
/// see that an unknown user still costs one hash (no timing difference). Not secure — tests only.
/// </summary>
public sealed class FakePasswordHasher : IPasswordHasher
{
    public int HashCalls { get; private set; }

    public string Hash(string password)
    {
        HashCalls++;
        return "hashed:" + password;
    }

    public bool Verify(string password, string passwordHash) => passwordHash == "hashed:" + password;
}

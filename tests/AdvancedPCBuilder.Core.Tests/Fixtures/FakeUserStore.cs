using AdvancedPCBuilder.Core.Application;

namespace AdvancedPCBuilder.Core.Tests.Fixtures;

/// <summary>In-memory <see cref="IUserStore"/> for unit tests.</summary>
public sealed class FakeUserStore : IUserStore
{
    private readonly Dictionary<string, UserAccount> _users;

    public FakeUserStore(params UserAccount[] users)
    {
        _users = users.ToDictionary(u => u.UserName);
    }

    public Task<UserAccount?> FindByUserNameAsync(string userName, CancellationToken cancellationToken = default) =>
        Task.FromResult(_users.GetValueOrDefault(userName));
}

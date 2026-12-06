using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Tests.Fixtures;

namespace AdvancedPCBuilder.Core.Tests.Application;

public class AuthServiceTests
{
    private static readonly UserAccount TechShopBuilder =
        new("builder@techshop", "techshop", UserRoles.Builder, "hashed:Demo123!");

    private readonly FakePasswordHasher _hasher = new();
    private readonly AuthService _service;

    public AuthServiceTests()
    {
        _service = new AuthService(new FakeUserStore(TechShopBuilder), _hasher);
    }

    [Fact]
    public async Task CorrectPassword_ReturnsUserWithTenantAndRole()
    {
        AuthenticatedUser? user = await _service.LoginAsync("builder@techshop", "Demo123!");

        Assert.Equal(new AuthenticatedUser("builder@techshop", "techshop", UserRoles.Builder), user);
    }

    [Fact]
    public async Task WrongPassword_ReturnsNull()
    {
        AuthenticatedUser? user = await _service.LoginAsync("builder@techshop", "wrong");

        Assert.Null(user);
    }

    [Fact]
    public async Task UnknownUser_ReturnsNull_AndStillHashesOnce()
    {
        AuthenticatedUser? user = await _service.LoginAsync("nobody@techshop", "Demo123!");

        Assert.Null(user);
        Assert.Equal(1, _hasher.HashCalls);   // same work as a wrong password → no timing hint
    }
}

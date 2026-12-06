using System.Net;
using System.Net.Http.Json;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// Settings a deployment gives as environment variables (here through the same configuration keys):
/// the demo password (<c>Seed__DemoPassword</c>) and the instance name shown for the stateless demo.
/// </summary>
public class DeploymentSettingsTests : IClassFixture<ApiFactory>
{
    private const string OtherDemoPassword = "Other-Demo-Password-1";

    private readonly ApiFactory _factory;

    public DeploymentSettingsTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ConfiguredDemoPassword_IsUsedForSeededUsers_AndTheDefaultNoLongerWorks()
    {
        // Seeding runs once, on an empty database, so this test needs its own fresh database file
        // (the class fixture may already have been seeded with the default password by the other test).
        using var freshDatabase = new ApiFactory();
        using WebApplicationFactory<Program> api = freshDatabase.WithWebHostBuilder(builder =>
            builder.UseSetting("Seed:DemoPassword", OtherDemoPassword));
        HttpClient client = api.CreateClient();

        HttpResponseMessage withConfigured = await client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(ApiFactory.TechShopBuilder, OtherDemoPassword));
        HttpResponseMessage withDefault = await client.PostAsJsonAsync(
            "/api/auth/login", new LoginRequest(ApiFactory.TechShopBuilder, SeedData.DemoPassword));

        Assert.Equal(HttpStatusCode.OK, withConfigured.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, withDefault.StatusCode);
    }

    [Fact]
    public async Task EveryResponse_NamesTheInstanceThatServedIt()
    {
        HttpClient client = _factory.CreateClient();

        HttpResponseMessage health = await client.GetAsync("/health");
        HttpResponseMessage noToken = await client.GetAsync("/api/components");

        Assert.Equal(Environment.MachineName, Assert.Single(health.Headers.GetValues("X-Instance-Id")));
        Assert.Equal(HttpStatusCode.Unauthorized, noToken.StatusCode);
        Assert.Equal(Environment.MachineName, Assert.Single(noToken.Headers.GetValues("X-Instance-Id")));
    }
}

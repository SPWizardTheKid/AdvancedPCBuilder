using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Api.Tests.Fixtures;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// The real API with <c>Cache:Enabled=true</c>. Redis is replaced by an in-memory <see cref="IDistributedCache"/>
/// (same interface), so no Redis server is needed. Shows end to end that a check fills the caller's cache entries
/// and that an Admin change through the normal endpoints is visible in the very next check (invalidation).
/// Own factory (own database); each test gets a fresh cache. The tests change different tenants/components.
/// </summary>
public class CacheApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string CheckUrl = "/api/compatibility/check";

    private readonly ApiFactory _factory;
    private readonly IDistributedCache _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
    private WebApplicationFactory<Program> _api = null!;

    public CacheApiTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync()
    {
        _api = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Cache:Enabled", "true");
            builder.UseSetting("ConnectionStrings:Redis", "redis-is-replaced-below:6379");
            builder.ConfigureTestServices(services => services.AddSingleton(_cache));
        });
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task Check_FillsTheEntriesOfItsComponentsAndSettings_ForTheCallersTenantOnly()
    {
        HttpClient builder = await ClientForAsync(ApiFactory.TechShopBuilder);

        CheckResponse result = await CheckAsync(builder, TestRequests.S1);

        Assert.Equal(414, result.RequiredPsuWatts);
        foreach (string id in TestRequests.S1.ReferencedIds())
        {
            Assert.NotNull(await _cache.GetAsync(CacheKeys.Component(ApiFactory.TechShop, id)));
        }
        Assert.Null(await _cache.GetAsync(CacheKeys.Component(ApiFactory.TechShop, "ts-psu-750")));   // not in S1
        Assert.NotNull(await _cache.GetAsync(CacheKeys.Settings(ApiFactory.TechShop)));
        Assert.Null(await _cache.GetAsync(CacheKeys.Settings(ApiFactory.PcMeistrai)));
    }

    [Fact]
    public async Task AdminChangesMargin_TheNextCheckUsesIt_OtherTenantUnchanged()
    {
        HttpClient admin = await ClientForAsync(ApiFactory.PcMeistraiAdmin);
        HttpClient builder = await ClientForAsync(ApiFactory.PcMeistraiBuilder);
        HttpClient otherTenant = await ClientForAsync(ApiFactory.TechShopBuilder);
        Assert.Equal(414, (await CheckAsync(builder, TestRequests.PcMeistraiS1)).RequiredPsuWatts);   // now cached
        Assert.Equal(414, (await CheckAsync(otherTenant, TestRequests.S1)).RequiredPsuWatts);

        HttpResponseMessage put = await admin.PutAsJsonAsync("/api/tenant/settings", new UpdateTenantSettingsRequest(25, 10));

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(432, (await CheckAsync(builder, TestRequests.PcMeistraiS1)).RequiredPsuWatts);
        Assert.Equal(414, (await CheckAsync(otherTenant, TestRequests.S1)).RequiredPsuWatts);
    }

    [Fact]
    public async Task AdminChangesPrice_TheNextCheckUsesIt()
    {
        HttpClient admin = await ClientForAsync(ApiFactory.TechShopAdmin);
        HttpClient builder = await ClientForAsync(ApiFactory.TechShopBuilder);
        int before = (await CheckAsync(builder, TestRequests.S1)).TotalPriceEur;   // now cached; CPU costs 199

        HttpResponseMessage put = await admin.PutAsJsonAsync("/api/components/ts-cpu-65-am5", new
        {
            name = "CPU AM5 65 W",
            type = "Cpu",
            priceEur = 150,
            specs = new { socket = "AM5", tdpW = 65 }
        });

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(before - 49, (await CheckAsync(builder, TestRequests.S1)).TotalPriceEur);
    }

    [Fact]
    public async Task AdminDeletesComponent_TheNextCheckNoLongerFindsIt()
    {
        HttpClient admin = await ClientForAsync(ApiFactory.TechShopAdmin);
        HttpClient builder = await ClientForAsync(ApiFactory.TechShopBuilder);
        HttpResponseMessage post = await admin.PostAsJsonAsync("/api/components", new
        {
            id = "ts-ssd-cache-test",
            name = "M.2 SSD (cache test)",
            type = "Storage",
            priceEur = 99,
            specs = new { @interface = "M2" }
        });
        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        BuildRequest withNewDrive = TestRequests.S1 with { Storage = [new ComponentQuantity("ts-ssd-cache-test", 1)] };
        await CheckAsync(builder, withNewDrive);   // the new drive is now cached

        HttpResponseMessage delete = await admin.DeleteAsync("/api/components/ts-ssd-cache-test");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        HttpResponseMessage check = await builder.PostAsJsonAsync(CheckUrl, withNewDrive);
        Assert.Equal(HttpStatusCode.BadRequest, check.StatusCode);
        var problem = await check.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(ApiFactory.Json);
        Assert.Contains("storage[0].id", problem!.Errors.Keys);
    }

    private async Task<HttpClient> ClientForAsync(string userName)
    {
        HttpClient client = _api.CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName, SeedData.DemoPassword));
        response.EnsureSuccessStatusCode();
        LoginResponse login = (await response.Content.ReadFromJsonAsync<LoginResponse>(ApiFactory.Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return client;
    }

    private static async Task<CheckResponse> CheckAsync(HttpClient client, object request)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(CheckUrl, request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CheckResponse>(ApiFactory.Json))!;
    }
}

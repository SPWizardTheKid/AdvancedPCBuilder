using System.Net;
using System.Net.Http.Json;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Http;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// Per-tenant settings: a Builder may read but not change them (403), an Admin may change them, and a
/// change affects ONLY that tenant's compatibility results. Own factory (own database), because tests
/// here change settings.
/// </summary>
public class TenantSettingsApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string SettingsUrl = "/api/tenant/settings";
    private const string CheckUrl = "/api/compatibility/check";

    private readonly ApiFactory _factory;
    private HttpClient _techshopAdmin = null!;
    private HttpClient _techshopBuilder = null!;
    private HttpClient _pcmeistraiAdmin = null!;
    private HttpClient _pcmeistraiBuilder = null!;

    public TenantSettingsApiTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _techshopAdmin = await _factory.CreateClientForAsync(ApiFactory.TechShopAdmin);
        _techshopBuilder = await _factory.CreateClientForAsync(ApiFactory.TechShopBuilder);
        _pcmeistraiAdmin = await _factory.CreateClientForAsync(ApiFactory.PcMeistraiAdmin);
        _pcmeistraiBuilder = await _factory.CreateClientForAsync(ApiFactory.PcMeistraiBuilder);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Builder_CanReadSettings_SeededWithSpecValues()
    {
        var settings = await _pcmeistraiBuilder.GetFromJsonAsync<TenantSettingsResponse>(SettingsUrl, ApiFactory.Json);

        Assert.Equal(new TenantSettingsResponse(20, 10), settings);
    }

    [Fact]
    public async Task Builder_PutSettings_Returns403_AndNothingChanges()
    {
        HttpResponseMessage response = await _pcmeistraiBuilder.PutAsJsonAsync(SettingsUrl, new UpdateTenantSettingsRequest(50, 20));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var settings = await _pcmeistraiBuilder.GetFromJsonAsync<TenantSettingsResponse>(SettingsUrl, ApiFactory.Json);
        Assert.Equal(new TenantSettingsResponse(20, 10), settings);
    }

    [Fact]
    public async Task Admin_PutOutOfRange_Returns400_WithBothFields()
    {
        HttpResponseMessage response = await _pcmeistraiAdmin.PutAsJsonAsync(SettingsUrl, new UpdateTenantSettingsRequest(101, 51));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(ApiFactory.Json);
        Assert.Equal(["safetyMarginPercent", "warningHeadroomPercent"], problem!.Errors.Keys.Order());
    }

    /// <summary>The Stage 3 criterion: one tenant's setting changes only that tenant's behaviour.</summary>
    [Fact]
    public async Task TechShopAdmin_SetsMargin25_TechShopS1Needs432W_PcMeistraiS1StillNeeds414W()
    {
        HttpResponseMessage put = await _techshopAdmin.PutAsJsonAsync(SettingsUrl, new UpdateTenantSettingsRequest(25, 10));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(new TenantSettingsResponse(25, 10), await put.Content.ReadFromJsonAsync<TenantSettingsResponse>(ApiFactory.Json));

        // Both builds have the same parts (P = 345 W); only the tenant differs.
        CheckResponse techshop = await CheckAsync(_techshopBuilder, TestRequests.S1);
        CheckResponse pcmeistrai = await CheckAsync(_pcmeistraiBuilder, TestRequests.PcMeistraiS1);

        Assert.Equal(432, techshop.RequiredPsuWatts);
        Assert.Equal(414, pcmeistrai.RequiredPsuWatts);
        var pcmeistraiSettings = await _pcmeistraiBuilder.GetFromJsonAsync<TenantSettingsResponse>(SettingsUrl, ApiFactory.Json);
        Assert.Equal(new TenantSettingsResponse(20, 10), pcmeistraiSettings);
    }

    private static async Task<CheckResponse> CheckAsync(HttpClient client, object request)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(CheckUrl, request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CheckResponse>(ApiFactory.Json))!;
    }
}

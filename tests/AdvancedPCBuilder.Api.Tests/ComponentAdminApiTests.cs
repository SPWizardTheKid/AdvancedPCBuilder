using System.Net;
using System.Net.Http.Json;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Api.Tests.Fixtures;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// Admin catalog management: only an Admin may add, replace or delete components (Builder → 403), and
/// only in the Admin's own tenant (another tenant's component ID → 404, the component stays unchanged).
/// A taken ID or a component still used by a saved build → 409.
/// Own factory (own database), because tests here change the catalog; each test uses its own new IDs.
/// </summary>
public class ComponentAdminApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string ComponentsUrl = "/api/components";
    private const string TechShopCpuUrl = "/api/components/ts-cpu-65-am5";

    private readonly ApiFactory _factory;
    private HttpClient _techshopAdmin = null!;
    private HttpClient _techshopBuilder = null!;
    private HttpClient _pcmeistraiAdmin = null!;

    public ComponentAdminApiTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _techshopAdmin = await _factory.CreateClientForAsync(ApiFactory.TechShopAdmin);
        _techshopBuilder = await _factory.CreateClientForAsync(ApiFactory.TechShopBuilder);
        _pcmeistraiAdmin = await _factory.CreateClientForAsync(ApiFactory.PcMeistraiAdmin);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SeededComponents_HaveTheirTenantsPrice()
    {
        var techshop = await _techshopBuilder.GetFromJsonAsync<ComponentResponse>(TechShopCpuUrl, ApiFactory.Json);
        var pcmeistrai = await _pcmeistraiAdmin.GetFromJsonAsync<ComponentResponse>("/api/components/pm-cpu-65-am5", ApiFactory.Json);

        Assert.Equal(199, techshop!.PriceEur);
        Assert.Equal(209, pcmeistrai!.PriceEur);   // same CPU model, the other shop's price
    }

    [Fact]
    public async Task Builder_PostComponent_Returns403_AndNothingIsAdded()
    {
        HttpResponseMessage response = await _techshopBuilder.PostAsJsonAsync(ComponentsUrl, NewCpu("ts-cpu-builder-try"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        HttpResponseMessage get = await _techshopBuilder.GetAsync($"{ComponentsUrl}/ts-cpu-builder-try");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [Fact]
    public async Task Builder_PutAndDelete_Return403()
    {
        HttpResponseMessage put = await _techshopBuilder.PutAsJsonAsync(TechShopCpuUrl, NewCpuBody(price: 1));
        HttpResponseMessage delete = await _techshopBuilder.DeleteAsync(TechShopCpuUrl);

        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }

    [Fact]
    public async Task Admin_PostComponent_Returns201_AndTheEngineUsesItImmediately()
    {
        HttpResponseMessage response = await _techshopAdmin.PostAsJsonAsync(ComponentsUrl, NewCpu("ts-cpu-95-am5"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/api/components/ts-cpu-95-am5", response.Headers.Location?.OriginalString);
        var created = await response.Content.ReadFromJsonAsync<ComponentResponse>(ApiFactory.Json);
        Assert.Equal(249, created!.PriceEur);

        // S1 with the new 95 W CPU: P = 345 - 65 + 95 = 375 → required 450 W.
        HttpResponseMessage check = await _techshopBuilder.PostAsJsonAsync(
            "/api/compatibility/check", TestRequests.S1 with { CpuId = "ts-cpu-95-am5" });
        var report = await check.Content.ReadFromJsonAsync<CheckResponse>(ApiFactory.Json);
        Assert.Equal(CompatibilityStatus.Approved, report!.Status);
        Assert.Equal(450, report.RequiredPsuWatts);
    }

    [Fact]
    public async Task Admin_PostInvalidComponent_Returns400_WithEveryBadField()
    {
        var body = new
        {
            id = "ts-cpu-bad",
            name = "",
            type = "Cpu",
            priceEur = -5,
            specs = new { socket = "", tdpW = 0 }
        };

        HttpResponseMessage response = await _techshopAdmin.PostAsJsonAsync(ComponentsUrl, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(ApiFactory.Json);
        Assert.Equal(["name", "priceEur", "specs.socket", "specs.tdpW"], problem!.Errors.Keys.Order());
    }

    [Fact]
    public async Task Admin_PostCoolerWithoutKind_Returns400_OnSpecs()
    {
        var body = new
        {
            id = "ts-cool-no-kind",
            name = "Cooler",
            type = "Cooler",
            priceEur = 40,
            specs = new { heightMm = 150, ramClearanceMm = 40, fanCount = 1 }   // "kind": "Air" is missing
        };

        HttpResponseMessage response = await _techshopAdmin.PostAsJsonAsync(ComponentsUrl, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(ApiFactory.Json);
        Assert.Equal(["specs"], problem!.Errors.Keys);
    }

    [Fact]
    public async Task Admin_PutOwnComponent_ChangesPrice()
    {
        await _techshopAdmin.PostAsJsonAsync(ComponentsUrl, NewCpu("ts-cpu-price-change"));

        HttpResponseMessage response = await _techshopAdmin.PutAsJsonAsync($"{ComponentsUrl}/ts-cpu-price-change", NewCpuBody(price: 199));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var after = await _techshopBuilder.GetFromJsonAsync<ComponentResponse>($"{ComponentsUrl}/ts-cpu-price-change", ApiFactory.Json);
        Assert.Equal(199, after!.PriceEur);
    }

    [Fact]
    public async Task Admin_CanSendBackExactlyWhatGetReturned_EvenForACooler()
    {
        const string url = "/api/components/ts-cool-aio-240";
        var read = await _techshopAdmin.GetFromJsonAsync<ComponentResponse>(url, ApiFactory.Json);
        Assert.Equal("Aio", read!.Specs["kind"]!.GetValue<string>());

        HttpResponseMessage response = await _techshopAdmin.PutAsJsonAsync(
            url, new { read.Name, read.Type, read.PriceEur, read.Specs }, ApiFactory.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PcMeistraiAdmin_PutTechShopComponent_Returns404_AndItIsUnchanged()
    {
        string before = await _techshopBuilder.GetStringAsync(TechShopCpuUrl);

        // Valid body, so the 404 cannot come from validation.
        HttpResponseMessage response = await _pcmeistraiAdmin.PutAsJsonAsync(TechShopCpuUrl, NewCpuBody(price: 1));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, await _techshopBuilder.GetStringAsync(TechShopCpuUrl));
    }

    [Fact]
    public async Task PcMeistraiAdmin_DeleteTechShopComponent_Returns404_AndItStillExists()
    {
        HttpResponseMessage response = await _pcmeistraiAdmin.DeleteAsync(TechShopCpuUrl);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _techshopBuilder.GetAsync(TechShopCpuUrl)).StatusCode);
    }

    [Fact]
    public async Task Admin_PostExistingId_Returns409_AndTheComponentIsUnchanged()
    {
        string before = await _techshopBuilder.GetStringAsync(TechShopCpuUrl);

        HttpResponseMessage response = await _techshopAdmin.PostAsJsonAsync(ComponentsUrl, NewCpu("ts-cpu-65-am5"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(before, await _techshopBuilder.GetStringAsync(TechShopCpuUrl));
    }

    [Fact]
    public async Task Admin_DeleteComponentUsedBySavedBuild_Returns409_AndItStillExists()
    {
        // ts-cpu-65-am5 is the CPU of techshop's seeded build "Biuro PC".
        HttpResponseMessage response = await _techshopAdmin.DeleteAsync(TechShopCpuUrl);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(ApiFactory.Json);
        Assert.Contains("Biuro PC", problem!.Detail);
        Assert.Equal(HttpStatusCode.OK, (await _techshopBuilder.GetAsync(TechShopCpuUrl)).StatusCode);
    }

    [Fact]
    public async Task Admin_DeleteOwnComponent_Returns204_ThenItIsGone()
    {
        await _techshopAdmin.PostAsJsonAsync(ComponentsUrl, NewCpu("ts-cpu-to-delete"));

        HttpResponseMessage response = await _techshopAdmin.DeleteAsync($"{ComponentsUrl}/ts-cpu-to-delete");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _techshopAdmin.GetAsync($"{ComponentsUrl}/ts-cpu-to-delete")).StatusCode);
    }

    /// <summary>A valid POST body for a 95 W AM5 CPU costing 249 EUR.</summary>
    private static object NewCpu(string id) => new
    {
        id,
        name = "CPU AM5 95 W",
        type = "Cpu",
        priceEur = 249,
        specs = new { socket = "AM5", tdpW = 95 }
    };

    /// <summary>A valid PUT body (no id: it is in the URL).</summary>
    private static object NewCpuBody(int price) => new
    {
        name = "CPU AM5 95 W",
        type = "Cpu",
        priceEur = price,
        specs = new { socket = "AM5", tdpW = 95 }
    };
}

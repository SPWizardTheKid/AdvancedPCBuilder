using System.Net;
using System.Net.Http.Json;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Api.Tests.Fixtures;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Core.Domain.Components;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// Rule R9 through the whole system: seeded connector data, Admin-entered connector data, and specs stored
/// before R9 existed. Own factory (own database), because one test adds components.
/// </summary>
public class GpuConnectorApiTests : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string CheckUrl = "/api/compatibility/check";
    private const string ComponentsUrl = "/api/components";

    private readonly ApiFactory _factory;
    private HttpClient _techshopAdmin = null!;

    public GpuConnectorApiTests(ApiFactory factory)
    {
        _factory = factory;
    }

    public async Task InitializeAsync()
    {
        _techshopAdmin = await _factory.CreateClientForAsync(ApiFactory.TechShopAdmin);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SixteenPinGpu_OnPsuWithTwoEightPin_IsRejectedByR9()
    {
        // S1 with the 425 W 16-pin GPU on the 600 W PSU (2 × 8-pin): adapter needs ⌈425 / 150⌉ = 3 plugs.
        CheckResponse report = await CheckAsync(TestRequests.S1 with { GpuId = "ts-gpu-425-300" });

        Assert.Equal(CompatibilityStatus.Rejected, report.Status);
        IssueResponse r9 = Assert.Single(report.Issues, issue => issue.Rule == RuleCodes.GpuConnectors);
        Assert.Equal(Severity.Error, r9.Severity);
        Assert.Equal(3, r9.Actual);
        Assert.Equal(2, r9.Limit);
        Assert.Equal(1, r9.Difference);
    }

    [Fact]
    public async Task SixteenPinGpu_OnPsuWithFourEightPin_IsAWarning()
    {
        CheckResponse report = await CheckAsync(TestRequests.S1 with { GpuId = "ts-gpu-425-300", PsuId = "ts-psu-750" });

        Assert.Equal(CompatibilityStatus.ApprovedWithWarnings, report.Status);
        IssueResponse r9 = Assert.Single(report.Issues, issue => issue.Rule == RuleCodes.GpuConnectors);
        Assert.Equal(Severity.Warning, r9.Severity);
        Assert.Equal(3, r9.Actual);
        Assert.Equal(4, r9.Limit);
    }

    [Fact]
    public async Task AdminEnteredConnectors_AreUsedByR9()
    {
        HttpResponseMessage created = await _techshopAdmin.PostAsJsonAsync(ComponentsUrl, new
        {
            id = "ts-gpu-200-3x8",
            name = "GPU 200 W, 270 mm, 3× 8-pin",
            type = "Gpu",
            priceEur = 349,
            specs = new { lengthMm = 270, boardPowerW = 200, powerConnectors = new { eightPin = 3, sixteenPin = 0 } }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        // S1 is Approved; this GPU needs 3 × 8-pin, the 600 W PSU has 2.
        CheckResponse report = await CheckAsync(TestRequests.S1 with { GpuId = "ts-gpu-200-3x8" });

        Assert.Equal(CompatibilityStatus.Rejected, report.Status);
        IssueResponse issue = Assert.Single(report.Issues);
        Assert.Equal(RuleCodes.GpuConnectors, issue.Rule);
        Assert.Equal(1, issue.Difference);
    }

    [Fact]
    public async Task NegativeConnectorCount_Returns400_WithTheFieldName()
    {
        HttpResponseMessage response = await _techshopAdmin.PostAsJsonAsync(ComponentsUrl, new
        {
            id = "ts-psu-negative",
            name = "PSU 650 W",
            type = "Psu",
            priceEur = 79,
            specs = new { wattage = 650, powerConnectors = new { eightPin = -1, sixteenPin = 0 } }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(ApiFactory.Json);
        Assert.Equal(["specs.powerConnectors.eightPin"], problem!.Errors.Keys);
    }

    [Fact]
    public void SpecJsonStoredBeforeR9_StillReads_WithoutConnectorData()
    {
        // Rows (and Redis entries) written before R9 have no "powerConnectors"; they must still load, and R9 skips them.
        var gpu = (GpuSpec)ComponentSpecSerializer.Deserialize(ComponentType.Gpu, """{"lengthMm":270,"boardPowerW":200}""");
        var psu = (PsuSpec)ComponentSpecSerializer.Deserialize(ComponentType.Psu, """{"wattage":600}""");

        Assert.Equal(new GpuSpec(270, 200), gpu);
        Assert.Null(gpu.PowerConnectors);
        Assert.Null(psu.PowerConnectors);
    }

    private async Task<CheckResponse> CheckAsync(object request)
    {
        HttpResponseMessage response = await _techshopAdmin.PostAsJsonAsync(CheckUrl, request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CheckResponse>(ApiFactory.Json))!;
    }
}

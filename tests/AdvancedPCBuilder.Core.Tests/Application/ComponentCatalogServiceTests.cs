using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Core.Domain.Components;
using AdvancedPCBuilder.Core.Tests.Fixtures;

namespace AdvancedPCBuilder.Core.Tests.Application;

public class ComponentCatalogServiceTests
{
    private static readonly ComponentInput ValidCpu =
        new("CPU AM5 95 W", ComponentType.Cpu, PriceEur: 249, new CpuSpec("AM5", TdpW: 95));

    private readonly FakeComponentCatalog _catalog = new();
    private readonly FakeBuildRepository _builds = new();
    private readonly ComponentCatalogService _service;

    public ComponentCatalogServiceTests()
    {
        _service = new ComponentCatalogService(_catalog, _builds);
    }

    [Fact]
    public async Task Create_Valid_IsAddedToTheCatalog()
    {
        CatalogChangeResult result = await _service.CreateAsync("ts-cpu-95-am5", ValidCpu);

        Assert.Equal(CatalogChangeStatus.Success, result.Status);
        CatalogComponent? saved = await _catalog.FindAsync("ts-cpu-95-am5");
        Assert.Equal(new CatalogComponent("ts-cpu-95-am5", "CPU AM5 95 W", ComponentType.Cpu, new CpuSpec("AM5", 95), 249), saved);
    }

    [Fact]
    public async Task Create_ExistingId_IsConflict()
    {
        CatalogChangeResult result = await _service.CreateAsync("ts-cpu-65-am5", ValidCpu);

        Assert.Equal(CatalogChangeStatus.Conflict, result.Status);
    }

    [Fact]
    public async Task Create_ExistingIdButInvalidInput_IsInvalid_ValidationComesFirst()
    {
        CatalogChangeResult result = await _service.CreateAsync("ts-cpu-65-am5", ValidCpu with { PriceEur = -1 });

        Assert.Equal(CatalogChangeStatus.Invalid, result.Status);
        Assert.Equal(["priceEur"], result.Errors.Keys);
    }

    [Theory]
    [InlineData("")]
    [InlineData("TS-CPU")]        // uppercase
    [InlineData("ts cpu")]        // space
    [InlineData("ts/../cpu")]     // path characters
    public async Task Create_BadId_IsInvalid(string id)
    {
        CatalogChangeResult result = await _service.CreateAsync(id, ValidCpu);

        Assert.Equal(CatalogChangeStatus.Invalid, result.Status);
        Assert.Equal(["id"], result.Errors.Keys);
    }

    [Fact]
    public async Task Create_AllFieldsWrong_AllReportedAtOnce_AndNothingAdded()
    {
        var input = new ComponentInput(Name: " ", ComponentType.Cpu, PriceEur: -1, new CpuSpec(Socket: "", TdpW: 0));

        CatalogChangeResult result = await _service.CreateAsync("ts-new", input);

        Assert.Equal(["name", "priceEur", "specs.socket", "specs.tdpW"], result.Errors.Keys.Order());
        Assert.Null(await _catalog.FindAsync("ts-new"));
    }

    [Fact]
    public async Task Create_SpecOfAnotherType_IsInvalid()
    {
        var input = ValidCpu with { Type = ComponentType.Gpu };   // a CpuSpec declared as a GPU

        CatalogChangeResult result = await _service.CreateAsync("ts-new", input);

        Assert.Equal(["specs"], result.Errors.Keys);
    }

    [Fact]
    public async Task Update_Existing_ReplacesIt()
    {
        CatalogChangeResult result = await _service.UpdateAsync("ts-cpu-65-am5", ValidCpu with { PriceEur = 150 });

        Assert.Equal(CatalogChangeStatus.Success, result.Status);
        Assert.Equal(150, (await _catalog.FindAsync("ts-cpu-65-am5"))!.PriceEur);
    }

    [Fact]
    public async Task Update_Unknown_IsNotFound_EvenWithInvalidInput()
    {
        // Not found is decided before validation: another tenant's ID is always 404, never 400.
        var invalid = new ComponentInput(null, null, null, null);

        CatalogChangeResult result = await _service.UpdateAsync("pm-cpu-65-am5", invalid);

        Assert.Equal(CatalogChangeStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task Delete_Unused_IsRemoved_SecondTimeNotFound()
    {
        Assert.Equal(CatalogChangeStatus.Success, (await _service.DeleteAsync("ts-cpu-65-am5")).Status);
        Assert.Equal(CatalogChangeStatus.NotFound, (await _service.DeleteAsync("ts-cpu-65-am5")).Status);
    }

    [Fact]
    public async Task Delete_UsedByASavedBuild_IsConflict_AndTheComponentStays()
    {
        var report = new CompatibilityReport(CompatibilityStatus.Approved, 414, []);
        _builds.Builds.Add(Guid.NewGuid(), new SavedBuild(Guid.NewGuid(), "Office PC", TestRequests.S1, report, DateTimeOffset.UtcNow));

        CatalogChangeResult result = await _service.DeleteAsync("ts-ssd-m2-1tb");   // S1's storage drive

        Assert.Equal(CatalogChangeStatus.Conflict, result.Status);
        Assert.Contains("'Office PC'", result.ConflictMessage);
        Assert.NotNull(await _catalog.FindAsync("ts-ssd-m2-1tb"));
    }
}

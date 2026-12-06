using AdvancedPCBuilder.Api.Tests.Fixtures;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Components;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// The catalog cache decorator (cache-aside, one entry per component) on an in-memory <see cref="IDistributedCache"/>
/// instead of Redis: hits/misses, only missing IDs reach the database, invalidation of exactly the changed component,
/// per-tenant keys, and specs that survive the trip through the cache.
/// </summary>
public class CachedComponentCatalogTests
{
    private const string TechShop = "techshop";

    private static readonly CatalogComponent Cpu = new("ts-cpu", "CPU AM5 65 W", ComponentType.Cpu, new CpuSpec("AM5", TdpW: 65), 199);
    private static readonly CatalogComponent Board = new("ts-mb", "Motherboard ATX AM5", ComponentType.Motherboard,
        new MotherboardSpec(FormFactor.Atx, "AM5", MemoryType.Ddr5, DimmSlots: 4, SataPorts: 6,
            M2Slots: [new M2SlotSpec("M2_1", []), new M2SlotSpec("M2_2", [5, 6])]), 189);
    private static readonly CatalogComponent Aio = new("ts-aio", "AIO 240 mm", ComponentType.Cooler,
        new AioCoolerSpec(RadiatorSizeMm: 240, RadiatorThicknessMm: 52, FanCount: 2), 119);
    private static readonly CatalogComponent Air = new("ts-air", "Air cooler 155 mm", ComponentType.Cooler,
        new AirCoolerSpec(HeightMm: 155, RamClearanceMm: 40, FanCount: 1), 39);

    private readonly IDistributedCache _cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

    private CachedComponentCatalog CachedFor(string tenantId, IComponentCatalog inner) =>
        new(inner, _cache, new FixedTenantContext(tenantId));

    [Fact]
    public async Task FirstLookup_LoadsFromDatabase_RepeatedLookupsComeFromTheCache()
    {
        var database = new CountingComponentCatalog(Cpu, Board, Aio, Air);
        CachedComponentCatalog catalog = CachedFor(TechShop, database);

        await catalog.FindByIdsAsync(["ts-cpu", "ts-mb"]);
        await catalog.FindByIdsAsync(["ts-mb", "ts-cpu"]);
        await catalog.FindAsync("ts-cpu");

        Assert.Equal(1, database.Reads);
        Assert.NotNull(await _cache.GetAsync(CacheKeys.Component(TechShop, "ts-cpu")));
        Assert.NotNull(await _cache.GetAsync(CacheKeys.Component(TechShop, "ts-mb")));
        Assert.Null(await _cache.GetAsync(CacheKeys.Component(TechShop, "ts-aio")));   // never asked for
    }

    [Fact]
    public async Task OnlyTheMissingIds_AreLoadedFromTheDatabase()
    {
        var database = new CountingComponentCatalog(Cpu, Board, Aio, Air);
        CachedComponentCatalog catalog = CachedFor(TechShop, database);
        await catalog.FindByIdsAsync(["ts-cpu", "ts-mb"]);

        IReadOnlyList<CatalogComponent> found = await catalog.FindByIdsAsync(["ts-cpu", "ts-mb", "ts-aio"]);

        Assert.Equal(["ts-aio"], database.LastRequestedIds);
        Assert.Equal(["ts-aio", "ts-cpu", "ts-mb"], found.Select(c => c.Id).Order());
    }

    [Fact]
    public async Task UnknownIds_AreMissingFromTheResult_AndNotStored()
    {
        CachedComponentCatalog catalog = CachedFor(TechShop, new CountingComponentCatalog(Cpu, Board));

        IReadOnlyList<CatalogComponent> found = await catalog.FindByIdsAsync(["ts-mb", "ts-unknown"]);
        CatalogComponent? missing = await catalog.FindAsync("ts-unknown");

        Assert.Equal(["ts-mb"], found.Select(c => c.Id));
        Assert.Null(missing);
        Assert.Null(await _cache.GetAsync(CacheKeys.Component(TechShop, "ts-unknown")));
    }

    [Fact]
    public async Task ComponentsReadFromTheCache_KeepNamePriceAndEverySpecField()
    {
        CachedComponentCatalog catalog = CachedFor(TechShop, new CountingComponentCatalog(Cpu, Board, Aio, Air));
        string[] ids = ["ts-cpu", "ts-mb", "ts-aio", "ts-air"];
        await catalog.FindByIdsAsync(ids);   // fills the cache

        IReadOnlyList<CatalogComponent> fromCache = await catalog.FindByIdsAsync(ids);

        Assert.Equal(4, fromCache.Count);
        foreach (CatalogComponent expected in new[] { Cpu, Board, Aio, Air })
        {
            CatalogComponent actual = Assert.Single(fromCache, c => c.Id == expected.Id);
            Assert.Equal((expected.Name, expected.Type, expected.PriceEur), (actual.Name, actual.Type, actual.PriceEur));
            Assert.Equal(expected.Spec.GetType(), actual.Spec.GetType());   // AIO stays AIO, air stays air
            Assert.Equal(ComponentSpecSerializer.Serialize(expected.Spec), ComponentSpecSerializer.Serialize(actual.Spec));
        }
    }

    [Fact]
    public async Task List_IsNotCached_AndAlwaysReadsTheDatabase()
    {
        var database = new CountingComponentCatalog(Cpu, Aio, Air);
        CachedComponentCatalog catalog = CachedFor(TechShop, database);

        IReadOnlyList<CatalogComponent> coolers = await catalog.ListAsync(ComponentType.Cooler);
        await catalog.ListAsync(type: null);

        Assert.Equal(["ts-aio", "ts-air"], coolers.Select(c => c.Id));
        Assert.Equal(2, database.Reads);
    }

    [Fact]
    public async Task Add_NewComponent_IsFoundAtOnce()
    {
        CachedComponentCatalog catalog = CachedFor(TechShop, new CountingComponentCatalog(Cpu));
        Assert.Null(await catalog.FindAsync("ts-air"));

        await catalog.AddAsync(Air);

        Assert.NotNull(await catalog.FindAsync("ts-air"));
    }

    [Fact]
    public async Task Update_RemovesOnlyThatComponentsEntry_NextLookupSeesTheNewPrice()
    {
        var database = new CountingComponentCatalog(Cpu, Air);
        CachedComponentCatalog catalog = CachedFor(TechShop, database);
        await catalog.FindByIdsAsync(["ts-cpu", "ts-air"]);

        bool updated = await catalog.UpdateAsync(Cpu with { PriceEur = 150 });

        Assert.True(updated);
        Assert.Null(await _cache.GetAsync(CacheKeys.Component(TechShop, "ts-cpu")));
        Assert.NotNull(await _cache.GetAsync(CacheKeys.Component(TechShop, "ts-air")));   // still valid, kept
        Assert.Equal(150, (await catalog.FindAsync("ts-cpu"))!.PriceEur);
        Assert.Equal(["ts-cpu"], database.LastRequestedIds);
    }

    [Fact]
    public async Task Delete_RemovesThatComponentsEntry_NextLookupNoLongerFindsIt()
    {
        CachedComponentCatalog catalog = CachedFor(TechShop, new CountingComponentCatalog(Cpu, Air));
        await catalog.FindByIdsAsync(["ts-cpu", "ts-air"]);

        bool deleted = await catalog.DeleteAsync("ts-air");

        Assert.True(deleted);
        Assert.Null(await catalog.FindAsync("ts-air"));
        Assert.NotNull(await catalog.FindAsync("ts-cpu"));
    }

    [Fact]
    public async Task SameComponentIdInTwoTenants_EachTenantGetsItsOwnEntry()
    {
        // The database key is (TenantId, Id), so two shops may use the same ID with different prices.
        CachedComponentCatalog techshop = CachedFor(TechShop, new CountingComponentCatalog(Cpu));
        CachedComponentCatalog pcmeistrai = CachedFor("pcmeistrai", new CountingComponentCatalog(Cpu with { PriceEur = 209 }));
        await techshop.FindAsync("ts-cpu");
        await pcmeistrai.FindAsync("ts-cpu");

        await techshop.UpdateAsync(Cpu with { PriceEur = 150 });

        Assert.Equal(150, (await techshop.FindAsync("ts-cpu"))!.PriceEur);
        Assert.Equal(209, (await pcmeistrai.FindAsync("ts-cpu"))!.PriceEur);
        Assert.NotNull(await _cache.GetAsync(CacheKeys.Component("pcmeistrai", "ts-cpu")));
    }
}

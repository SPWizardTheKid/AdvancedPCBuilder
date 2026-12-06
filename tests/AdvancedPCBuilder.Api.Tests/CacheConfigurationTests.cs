using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// The cache follows configuration (<c>Cache:Enabled</c>, <c>ConnectionStrings:Redis</c>): on → the ports are the
/// cache decorators around the database implementations; off → the database implementations directly.
/// No Redis server is needed: registering the Redis cache opens no connection.
/// </summary>
public class CacheConfigurationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public CacheConfigurationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    [InlineData("False")]
    public void Parse_MissingOrFalse_IsOff(string? enabled)
    {
        Assert.False(CacheOptions.Parse(enabled, redisConnectionString: null).Enabled);
    }

    [Fact]
    public void Parse_TrueWithRedisAddress_IsOn()
    {
        CacheOptions options = CacheOptions.Parse("true", "redis:6379");

        Assert.True(options.Enabled);
        Assert.Equal("redis:6379", options.RedisConnectionString);
    }

    [Theory]
    [InlineData("yes", "redis:6379")]
    [InlineData("1", "redis:6379")]
    [InlineData("true", null)]
    [InlineData("true", " ")]
    public void Parse_UnknownValue_OrOnWithoutRedisAddress_Throws(string enabled, string? redisConnectionString)
    {
        Assert.Throws<InvalidOperationException>(() => CacheOptions.Parse(enabled, redisConnectionString));
    }

    [Fact]
    public void AddInfrastructure_CacheOn_RegistersRedisAndTheDecorators()
    {
        using ServiceProvider provider = BuildInfrastructure(new CacheOptions(Enabled: true, "localhost:6379"));
        using IServiceScope scope = provider.CreateScope();

        Assert.IsAssignableFrom<RedisCache>(scope.ServiceProvider.GetRequiredService<IDistributedCache>());
        Assert.IsType<CachedComponentCatalog>(scope.ServiceProvider.GetRequiredService<IComponentCatalog>());
        Assert.IsType<CachedTenantSettingsStore>(scope.ServiceProvider.GetRequiredService<ITenantSettingsStore>());
    }

    [Fact]
    public void AddInfrastructure_CacheOff_RegistersTheDatabaseImplementationsOnly()
    {
        using ServiceProvider provider = BuildInfrastructure(new CacheOptions(Enabled: false, null));
        using IServiceScope scope = provider.CreateScope();

        Assert.Null(scope.ServiceProvider.GetService<IDistributedCache>());
        Assert.IsType<EfComponentCatalog>(scope.ServiceProvider.GetRequiredService<IComponentCatalog>());
        Assert.IsType<EfTenantSettingsStore>(scope.ServiceProvider.GetRequiredService<ITenantSettingsStore>());
    }

    [Fact]
    public void Api_DefaultConfiguration_HasTheCacheOff()
    {
        using IServiceScope scope = _factory.Services.CreateScope();

        Assert.IsType<EfComponentCatalog>(scope.ServiceProvider.GetRequiredService<IComponentCatalog>());
    }

    private static ServiceProvider BuildInfrastructure(CacheOptions cache)
    {
        var services = new ServiceCollection();
        services.AddScoped<ITenantContext>(_ => new FixedTenantContext(ApiFactory.TechShop));
        services.AddInfrastructure(new DatabaseOptions(DatabaseProvider.Sqlite, "Data Source=never-opened.db"), cache);
        return services.BuildServiceProvider();
    }
}

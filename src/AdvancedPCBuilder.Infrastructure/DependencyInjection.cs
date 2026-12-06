using AdvancedPCBuilder.Core.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;

namespace AdvancedPCBuilder.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the DbContext on the configured provider (PostgreSQL or SQLite), the optional Redis cache and the
    /// implementations of the Core ports. The caller must also register a scoped <see cref="ITenantContext"/>
    /// (the API does it per request).
    /// </summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, DatabaseOptions database, CacheOptions cache)
    {
        services.AddSingleton(database);
        services.AddDbContext<AppDbContext>(options =>
        {
            if (database.Provider == DatabaseProvider.Postgres)
            {
                options.UseNpgsql(database.ConnectionString);
            }
            else
            {
                options.UseSqlite(database.ConnectionString);
            }
        });
        if (cache.Enabled)
        {
            // Redis through IDistributedCache. The connection is opened on first use, not here.
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = cache.RedisConnectionString;
                options.InstanceName = CacheKeys.RedisInstanceName;
            });

            // Decorator: the services get the cached port, which wraps the database implementation.
            services.AddScoped<IComponentCatalog>(provider => new CachedComponentCatalog(
                new EfComponentCatalog(provider.GetRequiredService<AppDbContext>()),
                provider.GetRequiredService<IDistributedCache>(),
                provider.GetRequiredService<ITenantContext>()));
            services.AddScoped<ITenantSettingsStore>(provider => new CachedTenantSettingsStore(
                new EfTenantSettingsStore(provider.GetRequiredService<AppDbContext>()),
                provider.GetRequiredService<IDistributedCache>(),
                provider.GetRequiredService<ITenantContext>()));
        }
        else
        {
            services.AddScoped<IComponentCatalog, EfComponentCatalog>();
            services.AddScoped<ITenantSettingsStore, EfTenantSettingsStore>();
        }

        services.AddScoped<IBuildRepository, EfBuildRepository>();
        services.AddScoped<IUserStore, EfUserStore>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();   // stateless
        return services;
    }
}

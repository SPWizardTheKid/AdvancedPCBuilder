using AdvancedPCBuilder.Core.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AdvancedPCBuilder.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the DbContext on the configured provider (PostgreSQL or SQLite) and the implementations
    /// of the Core ports. The caller must also register a scoped <see cref="ITenantContext"/> (the API does it per request).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, DatabaseOptions database)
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
        services.AddScoped<IComponentCatalog, EfComponentCatalog>();
        services.AddScoped<IBuildRepository, EfBuildRepository>();
        services.AddScoped<ITenantSettingsStore, EfTenantSettingsStore>();
        services.AddScoped<IUserStore, EfUserStore>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();   // stateless
        return services;
    }
}

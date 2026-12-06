using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using Microsoft.EntityFrameworkCore;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// Prepares the database: creates or upgrades the schema, then seeds the demo tenants (<see cref="SeedData"/>).
/// Safe to run again: migrations already applied are skipped and seeding skips tenants that exist.
/// </summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(
        DbContextOptions<AppDbContext> options,
        DatabaseProvider provider,
        CompatibilityEngine engine,
        IPasswordHasher passwordHasher,
        string demoPassword,
        CancellationToken cancellationToken = default)
    {
        // Schema work reads and writes no tenant rows, so this context needs no real tenant.
        await using (var db = new AppDbContext(options, new FixedTenantContext("")))
        {
            if (provider == DatabaseProvider.Postgres)
            {
                await db.Database.MigrateAsync(cancellationToken);       // applies Migrations/ in order
            }
            else
            {
                await db.Database.EnsureCreatedAsync(cancellationToken); // SQLite: create the file from the model
            }
        }

        await SeedData.InitializeAsync(options, engine, passwordHasher, demoPassword, cancellationToken);
    }
}

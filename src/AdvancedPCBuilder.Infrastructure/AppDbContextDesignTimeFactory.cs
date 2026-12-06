using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// Used only by the <c>dotnet ef</c> tool (never at run time) to create the PostgreSQL model when a migration is added:
/// <c>dotnet ef migrations add &lt;Name&gt; --project src/AdvancedPCBuilder.Infrastructure</c>.
/// Adding a migration does not connect to a database, so the connection string is a placeholder.
/// </summary>
public sealed class AppDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=advancedpcbuilder")
            .Options;
        return new AppDbContext(options, new FixedTenantContext(""));
    }
}

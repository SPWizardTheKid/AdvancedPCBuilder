using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// EF Core context for ONE tenant (the one in <see cref="ITenantContext"/>). Tenant isolation is
/// enforced here, in the data layer, by two mechanisms:
/// 1. Global query filters: every query on tenant-owned tables gets "WHERE TenantId = @current";
///    the Tenants table gets "WHERE Id = @current" (a tenant sees only its own settings row).
/// 2. SaveChanges guard: new rows get the current TenantId; changing or deleting a row of
///    another tenant (including another tenant's Tenants row) throws <see cref="InvalidOperationException"/>.
/// The Users table is the one exception to (1): login must find a user before the tenant is known.
/// </summary>
public sealed class AppDbContext : DbContext
{
    private readonly ITenantContext _tenant;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
        : base(options)
    {
        _tenant = tenant;
    }

    public DbSet<TenantEntity> Tenants => Set<TenantEntity>();
    public DbSet<ComponentEntity> Components => Set<ComponentEntity>();
    public DbSet<SavedBuildEntity> SavedBuilds => Set<SavedBuildEntity>();
    public DbSet<UserEntity> Users => Set<UserEntity>();

    /// <summary>Used by the query filters. EF Core reads it again for every query of this context instance.</summary>
    private string CurrentTenantId => _tenant.TenantId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TenantEntity>(tenant =>
        {
            tenant.ToTable("Tenants");
            tenant.HasKey(t => t.Id);
            tenant.Property(t => t.Name).IsRequired();
            tenant.HasQueryFilter(t => t.Id == CurrentTenantId);
        });

        modelBuilder.Entity<ComponentEntity>(component =>
        {
            component.ToTable("Components");
            component.HasKey(c => new { c.TenantId, c.Id });
            component.Property(c => c.Type).HasConversion<string>();
            component.Property(c => c.Name).IsRequired();
            component.Property(c => c.SpecJson).IsRequired();
            component.HasOne<TenantEntity>().WithMany().HasForeignKey(c => c.TenantId);
            component.HasQueryFilter(c => c.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<SavedBuildEntity>(build =>
        {
            build.ToTable("SavedBuilds");
            build.HasKey(b => b.Id);
            build.Property(b => b.Name).IsRequired();
            build.Property(b => b.RequestJson).IsRequired();
            build.Property(b => b.ReportJson).IsRequired();
            // Concurrency token: UPDATE/DELETE SQL also checks "AND TenantId = @original",
            // so even a hand-crafted entity cannot touch another tenant's row.
            build.Property(b => b.TenantId).IsConcurrencyToken();
            build.HasIndex(b => b.TenantId);
            build.HasOne<TenantEntity>().WithMany().HasForeignKey(b => b.TenantId);
            build.HasQueryFilter(b => b.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<UserEntity>(user =>
        {
            user.ToTable("Users");
            user.HasKey(u => u.Id);
            user.Property(u => u.UserName).IsRequired();
            user.Property(u => u.PasswordHash).IsRequired();
            user.Property(u => u.Role).IsRequired();
            user.HasIndex(u => u.UserName).IsUnique();   // login is by user name only, so it must be unique
            user.HasOne<TenantEntity>().WithMany().HasForeignKey(u => u.TenantId);
            // No query filter on purpose (see UserEntity); writes still go through the SaveChanges guard.
        });
    }

    // Both overloads are overridden; the parameterless SaveChanges()/SaveChangesAsync() call these.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyTenantGuard();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyTenantGuard();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ApplyTenantGuard()
    {
        string currentTenantId = CurrentTenantId;

        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached)
            {
                continue;
            }

            if (string.IsNullOrEmpty(currentTenantId))
            {
                throw new InvalidOperationException("Tenant isolation: no current tenant, data cannot be changed.");
            }

            if (entry.State == EntityState.Added)
            {
                // A new row always belongs to the current tenant.
                if (string.IsNullOrEmpty(entry.Entity.TenantId))
                {
                    entry.Entity.TenantId = currentTenantId;
                }
                else if (entry.Entity.TenantId != currentTenantId)
                {
                    throw new InvalidOperationException(
                        $"Tenant isolation: cannot add a row for tenant '{entry.Entity.TenantId}' as tenant '{currentTenantId}'.");
                }
            }
            else
            {
                // Modified or Deleted: both the loaded (original) and the current owner must be the current tenant.
                string? originalTenantId = entry.Property(e => e.TenantId).OriginalValue;
                if (originalTenantId != currentTenantId || entry.Entity.TenantId != currentTenantId)
                {
                    throw new InvalidOperationException(
                        $"Tenant isolation: tenant '{currentTenantId}' cannot change a row of tenant '{originalTenantId}'.");
                }
            }
        }

        // The Tenants table: a tenant may add (seeding) or change (settings) only its own row.
        foreach (var entry in ChangeTracker.Entries<TenantEntity>())
        {
            if (entry.State is not (EntityState.Unchanged or EntityState.Detached) && entry.Entity.Id != currentTenantId)
            {
                throw new InvalidOperationException(
                    $"Tenant isolation: tenant '{currentTenantId}' cannot change the settings of tenant '{entry.Entity.Id}'.");
            }
        }
    }
}

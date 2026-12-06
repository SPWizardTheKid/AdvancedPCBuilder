using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// The database provider follows configuration (<c>Database:Provider</c>, env var <c>Database__Provider</c>),
/// and the PostgreSQL migrations match the current model. No PostgreSQL server is needed: choosing a provider
/// and comparing the model with the migrations never opens a connection.
/// </summary>
public class DatabaseConfigurationTests : IClassFixture<ApiFactory>
{
    private const string NpgsqlProviderName = "Npgsql.EntityFrameworkCore.PostgreSQL";
    private const string SqliteProviderName = "Microsoft.EntityFrameworkCore.Sqlite";
    private const string UnusedPostgresConnection = "Host=localhost;Database=never-opened";

    private readonly ApiFactory _factory;

    public DatabaseConfigurationTests(ApiFactory factory)
    {
        _factory = factory;
    }

    // ---- Reading the configuration values ----

    [Theory]
    [InlineData("Postgres", DatabaseProvider.Postgres)]
    [InlineData("postgres", DatabaseProvider.Postgres)]
    [InlineData("Sqlite", DatabaseProvider.Sqlite)]
    public void Parse_KnownProvider_ReturnsIt(string provider, DatabaseProvider expected)
    {
        DatabaseOptions options = DatabaseOptions.Parse(provider, "Data Source=x.db");

        Assert.Equal(expected, options.Provider);
        Assert.Equal("Data Source=x.db", options.ConnectionString);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("MySql")]
    [InlineData("7")]
    public void Parse_MissingOrUnknownProvider_Throws(string? provider)
    {
        Assert.Throws<InvalidOperationException>(() => DatabaseOptions.Parse(provider, "Data Source=x.db"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Parse_MissingConnectionString_Throws(string? connectionString)
    {
        Assert.Throws<InvalidOperationException>(() => DatabaseOptions.Parse("Postgres", connectionString));
    }

    // ---- DI registration ----

    [Theory]
    [InlineData(DatabaseProvider.Postgres, UnusedPostgresConnection, NpgsqlProviderName)]
    [InlineData(DatabaseProvider.Sqlite, "Data Source=never-opened.db", SqliteProviderName)]
    public void AddInfrastructure_RegistersTheConfiguredProvider(
        DatabaseProvider provider, string connectionString, string expectedProviderName)
    {
        var services = new ServiceCollection();
        services.AddScoped<ITenantContext>(_ => new FixedTenantContext(ApiFactory.TechShop));
        services.AddInfrastructure(new DatabaseOptions(provider, connectionString), new CacheOptions(Enabled: false, null));

        using ServiceProvider serviceProvider = services.BuildServiceProvider();
        using IServiceScope scope = serviceProvider.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(expectedProviderName, db.Database.ProviderName);
    }

    // ---- The real API (Program.cs) ----

    [Fact]
    public void Api_DefaultConfiguration_UsesSqlite()
    {
        using IServiceScope scope = _factory.Services.CreateScope();

        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(SqliteProviderName, db.Database.ProviderName);
    }

    [Fact]
    public void Api_ProviderPostgresInConfiguration_UsesNpgsql_AndDoesNotTouchTheDatabaseAtStartup()
    {
        // Same settings the containers get as environment variables. The host starts although no PostgreSQL
        // server exists: in Postgres mode only "--migrate" (the migrator container) changes the database.
        using WebApplicationFactory<Program> postgresApi = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:Provider", "Postgres");
            builder.UseSetting("ConnectionStrings:Default", UnusedPostgresConnection);
        });
        using IServiceScope scope = postgresApi.Services.CreateScope();

        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(NpgsqlProviderName, db.Database.ProviderName);
    }

    // ---- Migrations ----

    [Fact]
    public void PostgresMigrations_MatchTheCurrentModel()
    {
        // Fails when an entity or AppDbContext.OnModelCreating changed without "dotnet ef migrations add".
        using AppDbContext db = CreatePostgresContext();

        Assert.Contains(db.Database.GetMigrations(), migration => migration.EndsWith("_InitialCreate"));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static AppDbContext CreatePostgresContext()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(UnusedPostgresConnection)
            .Options;
        return new AppDbContext(options, new FixedTenantContext(""));
    }
}

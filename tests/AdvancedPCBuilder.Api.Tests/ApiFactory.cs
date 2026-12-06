using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// Starts the real API in memory (same Program.cs, same DI, same middleware) for integration tests.
/// Each factory gets its OWN SQLite file in the temp folder, so test classes never share data and
/// the developer's advancedpcbuilder.db is never touched. The API creates and seeds the file on
/// startup exactly as in production; the file is deleted when the factory is disposed.
/// Used as an xUnit class fixture: one factory (one database) per test class.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string TechShop = SeedData.TechShopId;
    public const string PcMeistrai = SeedData.PcMeistraiId;

    // Seeded demo users (password SeedData.DemoPassword).
    public const string TechShopAdmin = "admin@techshop";
    public const string TechShopBuilder = "builder@techshop";
    public const string PcMeistraiAdmin = "admin@pcmeistrai";
    public const string PcMeistraiBuilder = "builder@pcmeistrai";

    /// <summary>Signing key used only by the in-memory test server (never by a real deployment).</summary>
    public const string TestSigningKey = "test-only-signing-key-0123456789-abcdefghijklmnop";
    public const string JwtIssuer = "AdvancedPCBuilder";
    public const string JwtAudience = "AdvancedPCBuilder";

    /// <summary>Same JSON settings as the API: camelCase and enums as strings.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"advancedpcbuilder-test-{Guid.NewGuid():N}.db");

    private string ConnectionString => $"Data Source={_databasePath}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Override appsettings.json / user-secrets before Program.cs reads them.
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Jwt:SigningKey", TestSigningKey);
        // Tests never call the real Gemini, even if a developer has a key in user-secrets:
        // without a key the AI generator answers 503; tests that need a model replace it with a fake.
        builder.UseSetting("Ai:GeminiApiKey", "");
    }

    /// <summary>Logs in through POST /api/auth/login and returns the response (token, tenant, role).</summary>
    public async Task<LoginResponse> LoginAsync(string userName, string password = SeedData.DemoPassword)
    {
        HttpClient client = CreateClient();
        HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(userName, password));
        response.EnsureSuccessStatusCode();
        LoginResponse? login = await response.Content.ReadFromJsonAsync<LoginResponse>(Json);
        return login!;
    }

    /// <summary>An HTTP client that sends "Authorization: Bearer {token}" of the given user on every request.</summary>
    public async Task<HttpClient> CreateClientForAsync(string userName)
    {
        LoginResponse login = await LoginAsync(userName);
        return CreateClientWithToken(login.Token);
    }

    /// <summary>An HTTP client that sends exactly this token (used to test forged and tampered tokens).</summary>
    public HttpClient CreateClientWithToken(string token)
    {
        HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>
    /// A DbContext for one tenant on this factory's database (already created and seeded by the API).
    /// The caller disposes it.
    /// </summary>
    public AppDbContext CreateDbContext(string tenantId)
    {
        _ = Server;   // starts the API once (if not started yet), which creates and seeds the database

        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(ConnectionString)
            .Options;
        return new AppDbContext(options, new FixedTenantContext(tenantId));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        // Pooled SQLite connections keep the file open (Windows would refuse to delete it).
        SqliteConnection.ClearAllPools();
        File.Delete(_databasePath);
    }
}

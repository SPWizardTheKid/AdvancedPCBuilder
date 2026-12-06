using System.Text.Json.Serialization;
using AdvancedPCBuilder.Api;
using AdvancedPCBuilder.Api.Auth;
using AdvancedPCBuilder.Api.Endpoints;
using AdvancedPCBuilder.Api.Tenancy;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

// "--migrate": prepare the database (migrations + seed) and exit. The one-shot "migrator" container runs this,
// so API instances never race each other changing the schema when several of them start together.
bool migrateOnly = args.Contains("--migrate");

var builder = WebApplication.CreateBuilder(args);

// ---- Configuration (appsettings.json, overridden by environment variables such as Database__Provider).
// Fail at startup instead of silently using a wrong database, 0 W estimates or a missing/weak JWT key. ----
DatabaseOptions database = DatabaseOptions.Parse(
    builder.Configuration["Database:Provider"], builder.Configuration.GetConnectionString("Default"));
CacheOptions cache = CacheOptions.Parse(
    builder.Configuration["Cache:Enabled"], builder.Configuration.GetConnectionString("Redis"));
string demoPassword = builder.Configuration["Seed:DemoPassword"] is { Length: > 0 } configuredPassword
    ? configuredPassword
    : SeedData.DemoPassword;
PowerEstimates powerEstimates = builder.Configuration.GetSection("PowerEstimates").Get<PowerEstimates>()
    ?? throw new InvalidOperationException("Section 'PowerEstimates' is missing in appsettings.json.");
JwtOptions jwtOptions = JwtOptions.FromConfiguration(builder.Configuration);
GeminiOptions gemini = GeminiOptions.Parse(
    builder.Configuration["Ai:GeminiApiKey"], builder.Configuration["Ai:Model"], builder.Configuration["Ai:TimeoutSeconds"]);
BuildGeneratorSettings generatorSettings = BuildGeneratorSettings.Parse(builder.Configuration["Ai:MaxAttempts"]);

// ---- Services ----
builder.Services.AddCore(powerEstimates, generatorSettings);
builder.Services.AddInfrastructure(database, cache);

// AI build generator: Gemini over HttpClient. IHttpClientFactory creates the HttpClient (reuses connections);
// without an API key the client throws AiUnavailableException and POST /api/ai/generate answers 503.
builder.Services.AddSingleton(gemini);
builder.Services.AddHttpClient<IBuildSuggestionClient, GeminiBuildSuggestionClient>(client =>
{
    client.BaseAddress = new Uri(GeminiOptions.BaseAddress);
    client.Timeout = TimeSpan.FromSeconds(gemini.TimeoutSeconds);
});

// Login token: JwtTokenIssuer creates it, JwtBearer checks it on every request (signature, issuer, audience, expiry).
builder.Services.AddSingleton(jwtOptions);
builder.Services.AddSingleton<JwtTokenIssuer>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;   // keep the claim names exactly as in the token ("role", "tenant_id")
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = jwtOptions.CreateSigningKey(),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],   // reject tokens with any other algorithm ("none", RS256, ...)
            NameClaimType = AuthClaims.UserName,
            RoleClaimType = AuthClaims.Role
        };
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.AdminOnly, policy => policy.RequireRole(UserRoles.Admin));

// The tenant of a request comes from its token; the DbContext reads it as ITenantContext.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();

// JSON: camelCase (default) and enums as strings ("Rejected", "Error", "Cpu").
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// ProblemDetails (RFC 7807) bodies for errors the framework produces itself, e.g. malformed JSON → 400.
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

var app = builder.Build();

// ---- Database: create/upgrade the schema and seed both tenants (catalogs, builds, users) if they are missing.
// SQLite (tests, local dotnet run): on every start. PostgreSQL: only in "--migrate" mode (the migrator container). ----
if (migrateOnly || database.Provider == DatabaseProvider.Sqlite)
{
    using IServiceScope scope = app.Services.CreateScope();
    await DatabaseInitializer.InitializeAsync(
        scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>(),
        database.Provider,
        scope.ServiceProvider.GetRequiredService<CompatibilityEngine>(),
        scope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
        demoPassword);
}

if (migrateOnly)
{
    app.Logger.LogInformation("Database ({Provider}) migrated and seeded; exiting (--migrate).", database.Provider);
    return;
}

// ---- HTTP pipeline ----
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // In Development, malformed JSON throws BadHttpRequestException: keep its 400 instead of turning it into 500.
    StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError
});
app.UseStatusCodePages();          // ProblemDetails body for empty 4xx/5xx responses (unknown route 404, 401, 403)
// Stateless demo: every response names the instance (container host name) that served it, so with
// "docker compose up --scale api=2" you can see one token being accepted by both instances.
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Instance-Id"] = Environment.MachineName;
    await next(context);
});
// No pages here: the React frontend (frontend/) is served by nginx, which passes /api requests on to this API.
app.UseAuthentication();           // valid "Authorization: Bearer <token>" → HttpContext.User with its claims
app.UseAuthorization();            // endpoint rules below: no/invalid token → 401, wrong role → 403

app.MapOpenApi();                  // /openapi/v1.json
app.MapScalarApiReference();       // /scalar (interactive API page)
app.MapHealthChecks("/health");

// Every /api endpoint needs a valid token, except POST /api/auth/login (AllowAnonymous).
RouteGroupBuilder api = app.MapGroup("/api").RequireAuthorization();
api.MapAuthEndpoints();
api.MapCompatibilityEndpoints();
api.MapComponentEndpoints();
api.MapBuildEndpoints();
api.MapTenantSettingsEndpoints();
api.MapAiEndpoints();

app.Run();

/// <summary>Makes the generated Program class visible to WebApplicationFactory in Api.Tests.</summary>
public partial class Program;

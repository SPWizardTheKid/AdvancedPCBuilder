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

var builder = WebApplication.CreateBuilder(args);

// ---- Configuration. Fail at startup instead of silently using 0 W estimates or a missing/weak JWT key. ----
string connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Connection string 'Default' is missing in appsettings.json.");
PowerEstimates powerEstimates = builder.Configuration.GetSection("PowerEstimates").Get<PowerEstimates>()
    ?? throw new InvalidOperationException("Section 'PowerEstimates' is missing in appsettings.json.");
JwtOptions jwtOptions = JwtOptions.FromConfiguration(builder.Configuration);

// ---- Services ----
builder.Services.AddCore(powerEstimates);
builder.Services.AddInfrastructure(connectionString);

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

// ---- Database: create the SQLite file and seed both tenants (catalogs, builds, users) on first start ----
using (IServiceScope scope = app.Services.CreateScope())
{
    var dbOptions = scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>();
    var engine = scope.ServiceProvider.GetRequiredService<CompatibilityEngine>();
    var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
    await SeedData.InitializeAsync(dbOptions, engine, passwordHasher);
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
app.UseDefaultFiles();             // "/" → wwwroot/index.html (the simple demo page)
app.UseStaticFiles();              // serves files from wwwroot; no login needed for the page itself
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

app.Run();

/// <summary>Makes the generated Program class visible to WebApplicationFactory in Api.Tests.</summary>
public partial class Program;

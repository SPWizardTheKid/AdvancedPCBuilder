using System.Net;
using System.Net.Http.Json;
using System.Text;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// Login and token checks: who may call /api at all. A request is accepted only with a token this
/// server signed, that nobody changed and that has not expired; everything else is 401.
/// </summary>
public class AuthApiTests : IClassFixture<ApiFactory>
{
    private const string LoginUrl = "/api/auth/login";
    private const string MeUrl = "/api/auth/me";
    private const string ComponentsUrl = "/api/components";

    private readonly ApiFactory _factory;

    public AuthApiTests(ApiFactory factory)
    {
        _factory = factory;
    }

    // ---- Login ----

    [Theory]
    [InlineData(ApiFactory.TechShopAdmin, ApiFactory.TechShop, UserRoles.Admin)]
    [InlineData(ApiFactory.TechShopBuilder, ApiFactory.TechShop, UserRoles.Builder)]
    [InlineData(ApiFactory.PcMeistraiAdmin, ApiFactory.PcMeistrai, UserRoles.Admin)]
    [InlineData(ApiFactory.PcMeistraiBuilder, ApiFactory.PcMeistrai, UserRoles.Builder)]
    public async Task Login_SeededUser_Returns200_WithTokenTenantAndRole(string userName, string tenantId, string role)
    {
        LoginResponse login = await _factory.LoginAsync(userName);

        Assert.False(string.IsNullOrEmpty(login.Token));
        Assert.Equal(userName, login.UserName);
        Assert.Equal(tenantId, login.TenantId);
        Assert.Equal(role, login.Role);
        Assert.True(login.ExpiresAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Login_WrongPassword_Returns401()
    {
        HttpResponseMessage response = await PostLoginAsync(ApiFactory.TechShopBuilder, "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_UnknownUser_Returns401_WithTheSameBodyAsWrongPassword()
    {
        HttpResponseMessage unknownUser = await PostLoginAsync("nobody@techshop", SeedData.DemoPassword);
        HttpResponseMessage wrongPassword = await PostLoginAsync(ApiFactory.TechShopBuilder, "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        var unknownProblem = await unknownUser.Content.ReadFromJsonAsync<ProblemDetails>(ApiFactory.Json);
        var wrongProblem = await wrongPassword.Content.ReadFromJsonAsync<ProblemDetails>(ApiFactory.Json);
        // A client cannot tell from the answer whether the user name exists.
        Assert.Equal(wrongProblem!.Title, unknownProblem!.Title);
        Assert.Equal(wrongProblem.Detail, unknownProblem.Detail);
    }

    [Fact]
    public async Task Login_MissingFields_Returns400_WithBothErrors()
    {
        HttpResponseMessage response = await PostLoginAsync(null, null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(ApiFactory.Json);
        Assert.Equal(["password", "userName"], problem!.Errors.Keys.Order());
    }

    [Fact]
    public async Task Me_ReturnsUserTenantAndRoleFromTheToken()
    {
        HttpClient client = await _factory.CreateClientForAsync(ApiFactory.PcMeistraiBuilder);

        var me = await client.GetFromJsonAsync<CurrentUserResponse>(MeUrl, ApiFactory.Json);

        Assert.Equal(new CurrentUserResponse(ApiFactory.PcMeistraiBuilder, ApiFactory.PcMeistrai, UserRoles.Builder), me);
    }

    // ---- Requests without a valid token ----

    [Fact]
    public async Task NoToken_Returns401()
    {
        HttpResponseMessage response = await _factory.CreateClient().GetAsync(MeUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GarbageToken_Returns401()
    {
        HttpClient client = _factory.CreateClientWithToken("not-a-jwt");

        HttpResponseMessage response = await client.GetAsync(ComponentsUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TamperedToken_TenantChangedToTechShop_Returns401()
    {
        LoginResponse login = await _factory.LoginAsync(ApiFactory.PcMeistraiBuilder);
        // A JWT is "header.payload.signature". Change the tenant in the payload, keep the old signature.
        string[] parts = login.Token.Split('.');
        string payload = Base64UrlEncoder.Decode(parts[1]);
        Assert.Contains("\"tenant_id\":\"pcmeistrai\"", payload);
        string forgedPayload = payload.Replace("\"tenant_id\":\"pcmeistrai\"", "\"tenant_id\":\"techshop\"");
        string tamperedToken = $"{parts[0]}.{Base64UrlEncoder.Encode(forgedPayload)}.{parts[2]}";

        HttpResponseMessage response = await _factory.CreateClientWithToken(tamperedToken).GetAsync(ComponentsUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task TokenSignedWithAnotherKey_Returns401()
    {
        string forged = CreateToken(
            signingKey: "an-attackers-own-key-that-is-long-enough-0123456789",
            expires: DateTime.UtcNow.AddHours(1));

        HttpResponseMessage response = await _factory.CreateClientWithToken(forged).GetAsync(ComponentsUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ExpiredToken_Returns401()
    {
        // Correct key and claims, but expired 10 minutes ago (more than JwtBearer's 5-minute clock skew).
        string expired = CreateToken(ApiFactory.TestSigningKey, expires: DateTime.UtcNow.AddMinutes(-10));

        HttpResponseMessage response = await _factory.CreateClientWithToken(expired).GetAsync(ComponentsUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ControlToken_WithTheServerKey_IsAccepted()
    {
        // Proves the two tests above fail ONLY because of the key / the expiry, not because CreateToken is wrong.
        string valid = CreateToken(ApiFactory.TestSigningKey, expires: DateTime.UtcNow.AddHours(1));

        HttpResponseMessage response = await _factory.CreateClientWithToken(valid).GetAsync(ComponentsUrl);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_NeedsNoToken()
    {
        HttpResponseMessage response = await _factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private Task<HttpResponseMessage> PostLoginAsync(string? userName, string? password) =>
        _factory.CreateClient().PostAsJsonAsync(LoginUrl, new LoginRequest(userName, password));

    /// <summary>A token for admin@techshop built by hand, like an attacker would, with any key and expiry.</summary>
    private static string CreateToken(string signingKey, DateTime expires)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = ApiFactory.JwtIssuer,
            Audience = ApiFactory.JwtAudience,
            IssuedAt = expires.AddHours(-1),
            NotBefore = expires.AddHours(-1),
            Expires = expires,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = ApiFactory.TechShopAdmin,
                ["tenant_id"] = ApiFactory.TechShop,
                ["role"] = UserRoles.Admin
            }
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }
}

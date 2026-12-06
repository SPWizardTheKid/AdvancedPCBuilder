using System.Security.Claims;
using AdvancedPCBuilder.Api.Auth;
using AdvancedPCBuilder.Core.Application;

namespace AdvancedPCBuilder.Api.Tenancy;

/// <summary>
/// The tenant of the current HTTP request = the "tenant_id" claim of its validated login token.
/// Nothing the client sends besides the signed token (no header, no query parameter, no body field)
/// can change it. Without a valid token the tenant is empty: an empty tenant sees no rows and cannot save any.
/// The data layer reads it through <see cref="ITenantContext"/>.
/// </summary>
public sealed class HttpTenantContext : ITenantContext
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpTenantContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public string TenantId =>
        _httpContextAccessor.HttpContext?.User.FindFirstValue(AuthClaims.TenantId) ?? "";
}

namespace AdvancedPCBuilder.Api.Auth;

/// <summary>
/// Claim names inside our login token. Kept short and exactly as written in the token
/// (JwtBearer's MapInboundClaims is off, so .NET does not rename them).
/// </summary>
public static class AuthClaims
{
    /// <summary>Standard JWT "subject" claim: the user name, e.g. "builder@techshop".</summary>
    public const string UserName = "sub";

    /// <summary>The user's tenant. The data layer filters every query by this value.</summary>
    public const string TenantId = "tenant_id";

    /// <summary>"Admin" or "Builder" (see UserRoles).</summary>
    public const string Role = "role";
}

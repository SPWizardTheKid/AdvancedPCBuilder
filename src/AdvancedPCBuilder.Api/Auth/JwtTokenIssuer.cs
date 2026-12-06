using AdvancedPCBuilder.Core.Application;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AdvancedPCBuilder.Api.Auth;

/// <summary>A signed token and the moment it stops being accepted.</summary>
public sealed record IssuedToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// Creates the signed login token (JWT, HMAC-SHA256) for a user who passed <see cref="AuthService"/>.
/// The token carries the user name, tenant and role; the server trusts these claims only because
/// the signature proves that this server created them and nobody changed them since.
/// </summary>
public sealed class JwtTokenIssuer
{
    private readonly JwtOptions _options;
    private readonly SigningCredentials _credentials;
    private readonly JsonWebTokenHandler _handler = new();

    public JwtTokenIssuer(JwtOptions options)
    {
        _options = options;
        _credentials = new SigningCredentials(options.CreateSigningKey(), SecurityAlgorithms.HmacSha256);
    }

    public IssuedToken Issue(AuthenticatedUser user)
    {
        DateTime expiresAt = DateTime.UtcNow.AddMinutes(_options.LifetimeMinutes);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Expires = expiresAt,
            SigningCredentials = _credentials,
            Claims = new Dictionary<string, object>
            {
                [AuthClaims.UserName] = user.UserName,
                [AuthClaims.TenantId] = user.TenantId,
                [AuthClaims.Role] = user.Role
            }
        };

        return new IssuedToken(_handler.CreateToken(descriptor), new DateTimeOffset(expiresAt));
    }
}

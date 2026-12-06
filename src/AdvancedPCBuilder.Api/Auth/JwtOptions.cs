using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace AdvancedPCBuilder.Api.Auth;

/// <summary>
/// Settings of the login token, from the "Jwt" configuration section. Issuer, audience and lifetime
/// are in appsettings.json; the signing key is a secret and comes only from an environment variable
/// (Jwt__SigningKey) or, for local development, from dotnet user-secrets.
/// </summary>
public sealed class JwtOptions
{
    /// <summary>HS256 needs a key of at least 256 bits = 32 bytes.</summary>
    public const int MinSigningKeyBytes = 32;

    public string Issuer { get; init; } = "";
    public string Audience { get; init; } = "";
    public string SigningKey { get; init; } = "";
    public int LifetimeMinutes { get; init; }

    /// <summary>Reads and checks the section. Throws at startup instead of running with a weak or missing key.</summary>
    public static JwtOptions FromConfiguration(IConfiguration configuration)
    {
        JwtOptions options = configuration.GetSection("Jwt").Get<JwtOptions>()
            ?? throw new InvalidOperationException("Configuration section 'Jwt' is missing.");

        if (string.IsNullOrWhiteSpace(options.Issuer) || string.IsNullOrWhiteSpace(options.Audience))
        {
            throw new InvalidOperationException("Jwt:Issuer and Jwt:Audience are required.");
        }

        if (Encoding.UTF8.GetByteCount(options.SigningKey) < MinSigningKeyBytes)
        {
            throw new InvalidOperationException(
                $"Jwt:SigningKey is missing or shorter than {MinSigningKeyBytes} bytes. " +
                "Set the environment variable Jwt__SigningKey (Docker) or run " +
                "'dotnet user-secrets set Jwt:SigningKey <random text> --project src/AdvancedPCBuilder.Api' (local).");
        }

        if (options.LifetimeMinutes <= 0)
        {
            throw new InvalidOperationException("Jwt:LifetimeMinutes must be greater than 0.");
        }

        return options;
    }

    public SymmetricSecurityKey CreateSigningKey() => new(Encoding.UTF8.GetBytes(SigningKey));
}

namespace AdvancedPCBuilder.Api.Contracts;

/// <summary>Body of POST /api/auth/login. Fields are nullable so a missing field becomes a 400 with errors.</summary>
public sealed record LoginRequest(string? UserName, string? Password);

/// <summary>Successful login: the token to send as "Authorization: Bearer {token}" and who it belongs to.</summary>
public sealed record LoginResponse(string Token, DateTimeOffset ExpiresAt, string UserName, string TenantId, string Role);

/// <summary>GET /api/auth/me: the user, tenant and role read from the token.</summary>
public sealed record CurrentUserResponse(string UserName, string TenantId, string Role);

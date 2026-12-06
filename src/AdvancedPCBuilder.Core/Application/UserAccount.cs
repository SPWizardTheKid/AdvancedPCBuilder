namespace AdvancedPCBuilder.Core.Application;

/// <summary>A stored user as the user store returns it, including the password hash (never sent to clients).</summary>
public sealed record UserAccount(string UserName, string TenantId, string Role, string PasswordHash);

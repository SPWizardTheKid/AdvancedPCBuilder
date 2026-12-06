namespace AdvancedPCBuilder.Core.Application;

/// <summary>The result of a successful login: who the user is, which tenant they belong to and their role.</summary>
public sealed record AuthenticatedUser(string UserName, string TenantId, string Role);

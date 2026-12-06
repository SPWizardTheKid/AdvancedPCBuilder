namespace AdvancedPCBuilder.Api.Auth;

/// <summary>Names of the authorization policies registered in Program.cs.</summary>
public static class AuthPolicies
{
    /// <summary>Only users with the Admin role; a Builder gets 403 Forbidden.</summary>
    public const string AdminOnly = "AdminOnly";
}

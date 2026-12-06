using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Api.Contracts;

/// <summary>GET/PUT /api/tenant/settings response: the current tenant's PSU policy.</summary>
public sealed record TenantSettingsResponse(int SafetyMarginPercent, int WarningHeadroomPercent)
{
    public static TenantSettingsResponse From(PowerPolicy policy) =>
        new(policy.SafetyMarginPercent, policy.WarningHeadroomPercent);
}

/// <summary>PUT /api/tenant/settings body. Nullable so a missing field becomes a 400 with errors.</summary>
public sealed record UpdateTenantSettingsRequest(int? SafetyMarginPercent, int? WarningHeadroomPercent);

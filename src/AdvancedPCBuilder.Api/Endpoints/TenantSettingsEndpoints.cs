using AdvancedPCBuilder.Api.Auth;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AdvancedPCBuilder.Api.Endpoints;

/// <summary>
/// /api/tenant/settings — the current tenant's PSU policy. Any logged-in user may read it;
/// only an Admin may change it (a Builder gets 403). There is no tenant ID in the URL:
/// "my tenant" is always the one in the token.
/// </summary>
public static class TenantSettingsEndpoints
{
    public static void MapTenantSettingsEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/tenant").WithTags("Tenant settings");
        group.MapGet("/settings", GetAsync);
        group.MapPut("/settings", UpdateAsync).RequireAuthorization(AuthPolicies.AdminOnly);
    }

    private static async Task<Ok<TenantSettingsResponse>> GetAsync(
        TenantSettingsService service, CancellationToken cancellationToken)
    {
        PowerPolicy policy = await service.GetAsync(cancellationToken);
        return TypedResults.Ok(TenantSettingsResponse.From(policy));
    }

    /// <summary>200 with the saved settings; 400 when a value is missing or out of range (margin 0–100, headroom 0–50).</summary>
    private static async Task<Results<Ok<TenantSettingsResponse>, ValidationProblem>> UpdateAsync(
        UpdateTenantSettingsRequest? body, TenantSettingsService service, CancellationToken cancellationToken)
    {
        ValidationResult<PowerPolicy> result = await service.UpdateAsync(
            body?.SafetyMarginPercent, body?.WarningHeadroomPercent, cancellationToken);
        if (!result.IsValid)
        {
            return ApiProblems.Validation(result.Errors);
        }

        return TypedResults.Ok(TenantSettingsResponse.From(result.Value!));
    }
}

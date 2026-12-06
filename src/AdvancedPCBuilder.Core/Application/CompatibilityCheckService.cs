using AdvancedPCBuilder.Core.Domain.Build;
using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// Use case "check a build": validate and resolve the request, load the tenant's power policy,
/// then run the engine. Invalid input → validation errors (rules are not executed). Valid input →
/// a report, which may itself be Rejected (that is a business result, not an error).
/// </summary>
public sealed class CompatibilityCheckService
{
    private readonly BuildResolver _resolver;
    private readonly ITenantSettingsStore _settings;
    private readonly CompatibilityEngine _engine;

    public CompatibilityCheckService(BuildResolver resolver, ITenantSettingsStore settings, CompatibilityEngine engine)
    {
        _resolver = resolver;
        _settings = settings;
        _engine = engine;
    }

    public async Task<ValidationResult<CheckResult>> CheckAsync(
        BuildRequest request, CancellationToken cancellationToken = default)
    {
        ValidationResult<ResolvedBuild> resolved = await _resolver.ResolveAsync(request, cancellationToken);
        if (!resolved.IsValid)
        {
            return ValidationResult<CheckResult>.Failure(resolved.Errors);
        }

        // The tenant setting enters the core module here: same build, different policy → different result.
        PowerPolicy policy = await _settings.GetPowerPolicyAsync(cancellationToken);
        CompatibilityReport report = _engine.Check(resolved.Value!.Specification, policy);
        return ValidationResult<CheckResult>.Success(new CheckResult(report, resolved.Value.TotalPriceEur));
    }
}

using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// Use cases "read / change my shop's settings". Only the PSU policy is a setting: it changes the
/// result of the compatibility check (R5 and RequiredPsuWatts) for this tenant only.
/// Who may change it (Admin only) is decided by the API, not here.
/// </summary>
public sealed class TenantSettingsService
{
    public const int MaxSafetyMarginPercent = 100;
    public const int MaxWarningHeadroomPercent = 50;

    private readonly ITenantSettingsStore _store;

    public TenantSettingsService(ITenantSettingsStore store)
    {
        _store = store;
    }

    public Task<PowerPolicy> GetAsync(CancellationToken cancellationToken = default) =>
        _store.GetPowerPolicyAsync(cancellationToken);

    /// <summary>Validates both values (all errors at once) and saves them. Nullable: a missing field is an error.</summary>
    public async Task<ValidationResult<PowerPolicy>> UpdateAsync(
        int? safetyMarginPercent, int? warningHeadroomPercent, CancellationToken cancellationToken = default)
    {
        var errors = new ValidationErrors();
        CheckRange(errors, "safetyMarginPercent", safetyMarginPercent, MaxSafetyMarginPercent);
        CheckRange(errors, "warningHeadroomPercent", warningHeadroomPercent, MaxWarningHeadroomPercent);
        if (errors.HasErrors)
        {
            return ValidationResult<PowerPolicy>.Failure(errors.ToDictionary());
        }

        var policy = new PowerPolicy(safetyMarginPercent!.Value, warningHeadroomPercent!.Value);
        await _store.UpdatePowerPolicyAsync(policy, cancellationToken);
        return ValidationResult<PowerPolicy>.Success(policy);
    }

    private static void CheckRange(ValidationErrors errors, string field, int? value, int max)
    {
        if (value is null)
        {
            errors.Add(field, $"{field} is required.");
        }
        else if (value < 0 || value > max)
        {
            errors.Add(field, $"{field} must be between 0 and {max}.");
        }
    }
}

using AdvancedPCBuilder.Core.Domain.Build;

namespace AdvancedPCBuilder.Core.Domain.Compatibility.Rules;

/// <summary>
/// R5-PSU-POWER: the PSU must deliver the required power, with a safety margin.
/// required = ⌈P × (100 + SafetyMarginPercent) / 100⌉ (calculated by <see cref="PowerCalculator"/>).
/// Error:   required &gt; psu.Wattage; difference = required − psu.Wattage.
/// Warning: otherwise, if required × 100 &gt; psu.Wattage × (100 − WarningHeadroomPercent)
///          (less than headroom % left for upgrades). Equality with the PSU wattage is allowed (≤).
/// Margin and headroom are the current tenant's <see cref="PowerPolicy"/> (spec values 20 / 10).
/// </summary>
public sealed class PsuPowerRule : ICompatibilityRule
{
    private readonly PowerCalculator _power;

    public PsuPowerRule(PowerCalculator power)
    {
        _power = power;
    }

    public string Code => RuleCodes.PsuPower;

    public IEnumerable<CompatibilityIssue> Evaluate(CompatibilityContext context)
    {
        BuildSpecification build = context.Build;

        int required = _power.RequiredPsuWatts(build, context.Policy);
        int wattage = build.Psu.Wattage;
        int headroom = context.Policy.WarningHeadroomPercent;

        if (required > wattage)
        {
            int difference = required - wattage;
            yield return new CompatibilityIssue(
                Code,
                Severity.Error,
                $"Required PSU power {required} W exceeds the selected PSU power {wattage} W (short by {difference} W).",
                Actual: required,
                Limit: wattage,
                Difference: difference);
        }
        else if (required * 100 > wattage * (100 - headroom))
        {
            yield return new CompatibilityIssue(
                Code,
                Severity.Warning,
                $"Required PSU power {required} W leaves less than {headroom} % headroom on the {wattage} W PSU (no room for upgrades).",
                Actual: required,
                Limit: wattage);
        }
    }
}

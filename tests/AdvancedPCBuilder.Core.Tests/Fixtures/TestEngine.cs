using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Core.Tests.Fixtures;

/// <summary>Creates an engine with ALL rules, from the same list the application uses (CompatibilityRules).</summary>
public static class TestEngine
{
    public static CompatibilityEngine Create() => Create(TestComponents.SpecPowerEstimates);

    public static CompatibilityEngine Create(PowerEstimates estimates)
    {
        var power = new PowerCalculator(estimates);
        return new CompatibilityEngine(CompatibilityRules.CreateDefault(power), power);
    }

    public static PowerCalculator Power() => new(TestComponents.SpecPowerEstimates);
}

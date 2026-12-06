using AdvancedPCBuilder.Core.Domain.Compatibility.Rules;

namespace AdvancedPCBuilder.Core.Domain.Compatibility;

/// <summary>
/// The ONE list of rules the system runs, in report order. The application (DI in Api/CoreServices.cs)
/// and the unit tests (TestEngine) both build the engine from this list, so they cannot drift apart.
/// To add a rule: write a new <see cref="ICompatibilityRule"/> class and add ONE line here.
/// The engine and the existing rules do not change (Open/Closed).
/// </summary>
public static class CompatibilityRules
{
    public static IReadOnlyList<ICompatibilityRule> CreateDefault(PowerCalculator power) =>
    [
        new FormFactorRule(),
        new CoolerHeightRule(),
        new RadiatorMountRule(),
        new GpuLengthRule(),
        new SocketRule(),
        new PsuPowerRule(power),
        new RamTypeRule(),
        new RamClearanceRule(),
        new M2SataSharingRule(),
        new GpuPowerConnectorRule()
    ];
}

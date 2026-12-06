namespace AdvancedPCBuilder.Core.Domain.Compatibility;

/// <summary>
/// The tenant's PSU policy (per-tenant setting, Stage 3). Each shop decides how careful it wants to be:
/// a bigger margin makes the required PSU power higher, a bigger headroom makes R5 warn earlier.
/// The spec values (§3.3) are 20 and 10; they are the seeded defaults, not constants in code.
/// </summary>
/// <param name="SafetyMarginPercent">required = ⌈P × (100 + margin) / 100⌉. Allowed 0–100.</param>
/// <param name="WarningHeadroomPercent">R5 warns when less than this % of the PSU is left. Allowed 0–50.</param>
public sealed record PowerPolicy(int SafetyMarginPercent, int WarningHeadroomPercent);

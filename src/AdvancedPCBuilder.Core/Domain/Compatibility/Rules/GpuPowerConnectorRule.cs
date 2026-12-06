using AdvancedPCBuilder.Core.Domain.Build;
using AdvancedPCBuilder.Core.Domain.Components;

namespace AdvancedPCBuilder.Core.Domain.Compatibility.Rules;

/// <summary>
/// R9-GPU-CONNECTORS: the PSU must have the PCIe power connectors the GPU needs.
/// Skipped when no GPU is selected or when the GPU or the PSU has no connector data (null = unknown).
/// 1. 8-pin:  missing8 = gpu.EightPin − psu.EightPin; missing8 &gt; 0 → Error
///            (actual = gpu.EightPin, limit = psu.EightPin, difference = missing8).
/// 2. 16-pin: missing16 = gpu.SixteenPin − psu.SixteenPin; if missing16 &gt; 0, an adapter can feed the 16-pin
///            socket from spare 8-pin cables (150 W each):
///            adapterPlugs = missing16 × ⌈gpu.BoardPowerW / 150⌉, spare8 = max(0, psu.EightPin − gpu.EightPin).
///            spare8 ≥ adapterPlugs → Warning (works with the adapter);
///            otherwise Error (actual = adapterPlugs, limit = spare8, difference = adapterPlugs − spare8).
/// Added in Stage 3 without changing the engine or the other rules (extensibility, spec §3.4).
/// </summary>
public sealed class GpuPowerConnectorRule : ICompatibilityRule
{
    /// <summary>Power of one PCIe 8-pin connector, in watts.</summary>
    public const int EightPinWatts = 150;

    public string Code => RuleCodes.GpuConnectors;

    public IEnumerable<CompatibilityIssue> Evaluate(CompatibilityContext context)
    {
        BuildSpecification build = context.Build;
        PowerConnectors? needs = build.Gpu?.PowerConnectors;
        PowerConnectors? has = build.Psu.PowerConnectors;

        if (build.Gpu is null || needs is null || has is null)
        {
            yield break;
        }

        int missingEightPin = needs.EightPin - has.EightPin;
        if (missingEightPin > 0)
        {
            yield return new CompatibilityIssue(
                Code,
                Severity.Error,
                $"The GPU needs {needs.EightPin} PCIe 8-pin connectors, the PSU has {has.EightPin} (missing {missingEightPin}).",
                Actual: needs.EightPin,
                Limit: has.EightPin,
                Difference: missingEightPin);
        }

        int missingSixteenPin = needs.SixteenPin - has.SixteenPin;
        if (missingSixteenPin <= 0)
        {
            yield break;
        }

        // (W + 149) / 150 = ⌈W / 150⌉ in integers: a 425 W card needs a 3 × 8-pin adapter.
        int adapterPlugs = missingSixteenPin * ((build.Gpu.BoardPowerW + EightPinWatts - 1) / EightPinWatts);
        int spareEightPin = Math.Max(0, has.EightPin - needs.EightPin);

        if (spareEightPin >= adapterPlugs)
        {
            yield return new CompatibilityIssue(
                Code,
                Severity.Warning,
                $"The PSU has no 16-pin connector for the GPU; it works with an adapter from {adapterPlugs} spare 8-pin cables (the PSU has {spareEightPin} spare).",
                Actual: adapterPlugs,
                Limit: spareEightPin);
        }
        else
        {
            int difference = adapterPlugs - spareEightPin;
            yield return new CompatibilityIssue(
                Code,
                Severity.Error,
                $"The PSU has no 16-pin connector for the GPU, and an adapter needs {adapterPlugs} spare 8-pin cables; the PSU has {spareEightPin} spare (missing {difference}).",
                Actual: adapterPlugs,
                Limit: spareEightPin,
                Difference: difference);
        }
    }
}

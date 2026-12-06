namespace AdvancedPCBuilder.Core.Domain.Compatibility;

/// <summary>
/// Fixed power estimates for components without a rated power value (spec §3.3).
/// The values come from configuration (appsettings.json section "PowerEstimates"), not from code.
/// They are global, the same for every tenant. The per-tenant margins are in <see cref="PowerPolicy"/>.
/// </summary>
public sealed record PowerEstimates
{
    public int MotherboardW { get; init; }
    public int RamModuleW { get; init; }
    public int M2SsdW { get; init; }
    public int SataSsdW { get; init; }
    public int HddW { get; init; }

    /// <summary>Per fan, both case fans and cooler fans.</summary>
    public int FanW { get; init; }

    public int AioPumpW { get; init; }
}

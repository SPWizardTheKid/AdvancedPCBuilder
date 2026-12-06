namespace AdvancedPCBuilder.Core.Domain.Components;

/// <param name="Wattage">Rated output power in watts.</param>
/// <param name="PowerConnectors">PCIe power cables of the PSU (rule R9). Optional: null = unknown, R9 is skipped.</param>
public sealed record PsuSpec(int Wattage, PowerConnectors? PowerConnectors = null) : ComponentSpec;

namespace AdvancedPCBuilder.Core.Domain.Components;

/// <param name="LengthMm">Card length in millimetres.</param>
/// <param name="BoardPowerW">Total board power (TBP) in watts.</param>
/// <param name="PowerConnectors">PCIe power sockets on the card (rule R9). Optional: null = unknown, R9 is skipped.</param>
public sealed record GpuSpec(int LengthMm, int BoardPowerW, PowerConnectors? PowerConnectors = null) : ComponentSpec;

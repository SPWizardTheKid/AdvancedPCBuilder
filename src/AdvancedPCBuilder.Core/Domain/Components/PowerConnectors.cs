namespace AdvancedPCBuilder.Core.Domain.Components;

/// <summary>
/// PCIe power connectors, used by rule R9. On a GPU: the sockets the card needs; on a PSU: the cables it has.
/// A GPU 6-pin socket counts as 8-pin, because PSU cables are "6+2"-pin and fit both.
/// </summary>
/// <param name="EightPin">PCIe 8-pin (6+2) connectors, 150 W each.</param>
/// <param name="SixteenPin">16-pin 12V-2x6 / 12VHPWR connectors (up to 600 W each).</param>
public sealed record PowerConnectors(int EightPin, int SixteenPin);

using AdvancedPCBuilder.Core.Domain.Components;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// Checks a spec entered by an Admin before it goes into the catalog, so the rules never see
/// impossible values (missing socket, 0 W PSU, a case with no supported form factors, ...).
/// Every number must be between its minimum and <see cref="MaxValue"/>. Error keys use the JSON
/// field names, e.g. "specs.tdpW", "specs.m2Slots[1].name".
/// </summary>
public static class ComponentSpecValidator
{
    /// <summary>No PC part has 10 000 mm or 10 000 W; the limit also keeps power sums far from int overflow.</summary>
    public const int MaxValue = 10_000;

    public static void Validate(ComponentType type, ComponentSpec? spec, ValidationErrors errors)
    {
        switch (spec)
        {
            case null:
                errors.Add("specs", "specs is required.");
                break;

            case CpuSpec cpu when type == ComponentType.Cpu:
                RequireText(errors, "specs.socket", cpu.Socket);
                CheckRange(errors, "specs.tdpW", cpu.TdpW, min: 1);
                break;

            case MotherboardSpec board when type == ComponentType.Motherboard:
                CheckDefined(errors, "specs.formFactor", board.FormFactor);
                RequireText(errors, "specs.socket", board.Socket);
                CheckDefined(errors, "specs.memoryType", board.MemoryType);
                CheckRange(errors, "specs.dimmSlots", board.DimmSlots, min: 1);
                CheckRange(errors, "specs.sataPorts", board.SataPorts, min: 0);
                ValidateM2Slots(errors, board);
                break;

            case RamSpec ram when type == ComponentType.Ram:
                CheckDefined(errors, "specs.memoryType", ram.MemoryType);
                CheckRange(errors, "specs.heightMm", ram.HeightMm, min: 1);
                break;

            case GpuSpec gpu when type == ComponentType.Gpu:
                CheckRange(errors, "specs.lengthMm", gpu.LengthMm, min: 1);
                CheckRange(errors, "specs.boardPowerW", gpu.BoardPowerW, min: 1);
                ValidatePowerConnectors(errors, gpu.PowerConnectors);
                break;

            case AirCoolerSpec air when type == ComponentType.Cooler:
                CheckRange(errors, "specs.heightMm", air.HeightMm, min: 1);
                CheckRange(errors, "specs.ramClearanceMm", air.RamClearanceMm, min: 0);
                CheckRange(errors, "specs.fanCount", air.FanCount, min: 0);
                break;

            case AioCoolerSpec aio when type == ComponentType.Cooler:
                CheckRange(errors, "specs.radiatorSizeMm", aio.RadiatorSizeMm, min: 1);
                CheckRange(errors, "specs.radiatorThicknessMm", aio.RadiatorThicknessMm, min: 1);
                CheckRange(errors, "specs.fanCount", aio.FanCount, min: 0);
                break;

            case CaseSpec pcCase when type == ComponentType.Case:
                if (pcCase.SupportedFormFactors is null || pcCase.SupportedFormFactors.Count == 0)
                {
                    errors.Add("specs.supportedFormFactors", "specs.supportedFormFactors needs at least one form factor.");
                }
                else
                {
                    foreach (FormFactor formFactor in pcCase.SupportedFormFactors)
                    {
                        CheckDefined(errors, "specs.supportedFormFactors", formFactor);
                    }
                }
                CheckRange(errors, "specs.maxCoolerHeightMm", pcCase.MaxCoolerHeightMm, min: 1);
                CheckRange(errors, "specs.maxGpuLengthMm", pcCase.MaxGpuLengthMm, min: 1);
                if (pcCase.SupportedFrontRadiatorsMm is null)
                {
                    errors.Add("specs.supportedFrontRadiatorsMm", "specs.supportedFrontRadiatorsMm is required (use [] for none).");
                }
                else
                {
                    foreach (int size in pcCase.SupportedFrontRadiatorsMm)
                    {
                        CheckRange(errors, "specs.supportedFrontRadiatorsMm", size, min: 1);
                    }
                }
                break;

            case PsuSpec psu when type == ComponentType.Psu:
                CheckRange(errors, "specs.wattage", psu.Wattage, min: 1);
                ValidatePowerConnectors(errors, psu.PowerConnectors);
                break;

            case StorageSpec storage when type == ComponentType.Storage:
                CheckDefined(errors, "specs.interface", storage.Interface);
                break;

            default:
                errors.Add("specs", $"specs do not describe a {type}.");
                break;
        }
    }

    /// <summary>Slots may be empty; every slot needs a name, and shared SATA ports must exist on the board.</summary>
    private static void ValidateM2Slots(ValidationErrors errors, MotherboardSpec board)
    {
        if (board.M2Slots is null)
        {
            errors.Add("specs.m2Slots", "specs.m2Slots is required (use [] for none).");
            return;
        }

        for (int i = 0; i < board.M2Slots.Count; i++)
        {
            M2SlotSpec? slot = board.M2Slots[i];
            string field = $"specs.m2Slots[{i}]";
            if (slot is null)
            {
                errors.Add(field, $"{field} is required.");
                continue;
            }

            RequireText(errors, $"{field}.name", slot.Name);
            if (slot.SharedSataPorts is null)
            {
                errors.Add($"{field}.sharedSataPorts", $"{field}.sharedSataPorts is required (use [] for none).");
                continue;
            }

            foreach (int port in slot.SharedSataPorts)
            {
                if (port < 1 || port > board.SataPorts)
                {
                    errors.Add($"{field}.sharedSataPorts", $"SATA port {port} does not exist (the board has {board.SataPorts}).");
                }
            }
        }
    }

    /// <summary>Optional (null = unknown, rule R9 is skipped); when given, the counts must not be negative.</summary>
    private static void ValidatePowerConnectors(ValidationErrors errors, PowerConnectors? connectors)
    {
        if (connectors is null)
        {
            return;
        }

        CheckRange(errors, "specs.powerConnectors.eightPin", connectors.EightPin, min: 0);
        CheckRange(errors, "specs.powerConnectors.sixteenPin", connectors.SixteenPin, min: 0);
    }

    private static void RequireText(ValidationErrors errors, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(field, $"{field} is required.");
        }
    }

    private static void CheckRange(ValidationErrors errors, string field, int value, int min)
    {
        if (value < min || value > MaxValue)
        {
            errors.Add(field, $"{field} must be between {min} and {MaxValue}.");
        }
    }

    /// <summary>JSON can carry a number that is not a valid enum value (e.g. "formFactor": 42).</summary>
    private static void CheckDefined<TEnum>(ValidationErrors errors, string field, TEnum value)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            errors.Add(field, $"{field} has an unknown value '{value}'.");
        }
    }
}

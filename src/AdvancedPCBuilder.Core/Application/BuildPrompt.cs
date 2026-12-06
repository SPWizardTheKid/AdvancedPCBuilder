using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// Writes the text sent to the AI model: the task, the tenant's catalog with prices and specs, the rules in
/// words, the answer format and, on a retry, the previous answer with the reasons it was not accepted.
/// The rules here are only guidance for the model; the engine still checks every answer.
/// </summary>
public static class BuildPrompt
{
    /// <summary>JSON for specs in the prompt and for reading the answer: camelCase, enums as strings ("Ddr5").</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>The answer shape the model must return (the "build" object is the body of POST /api/compatibility/check).</summary>
    public const string AnswerFormat = """
        {"build": {"cpuId": "...", "motherboardId": "...", "ram": {"id": "...", "quantity": 2},
                   "gpuId": "... or null", "cpuCoolerId": "... or null", "caseId": "...", "psuId": "...",
                   "storage": [{"id": "...", "quantity": 1}], "caseFans": 2},
         "explanation": "One or two sentences: why this build fits the purpose."}
        """;

    /// <param name="previous">Every earlier answer of this request with its problems; empty on the first attempt.</param>
    public static string Create(
        string purpose,
        int budgetEur,
        IReadOnlyList<CatalogComponent> catalog,
        PowerPolicy policy,
        PowerEstimates estimates,
        IReadOnlyList<GenerationAttempt> previous)
    {
        var text = new StringBuilder();
        text.AppendLine("You are the PC build assistant of a computer shop. Choose ONE desktop PC build from the shop's catalog.");
        text.AppendLine($"Purpose (written by the customer): {purpose}");
        text.AppendLine($"Budget: the total price (price × quantity of every part) must be at most {budgetEur} EUR.");
        text.AppendLine();

        text.AppendLine("Catalog (one JSON object per line; use ONLY these IDs, each in the field of its type):");
        foreach (CatalogComponent component in catalog.OrderBy(component => component.Type).ThenBy(component => component.PriceEur))
        {
            // "specs" is typed object, so the serializer writes the real spec record's fields (e.g. socket, tdpW).
            var line = new { component.Id, component.Type, component.Name, component.PriceEur, Specs = (object)component.Spec };
            text.AppendLine(JsonSerializer.Serialize(line, Json));
        }
        text.AppendLine();

        text.AppendLine("Required parts: CPU, motherboard, RAM (id + quantity), case, PSU. Optional: GPU, CPU cooler, storage drives, case fans (0-10).");
        text.AppendLine("The shop's compatibility engine checks the build with these rules:");
        text.AppendLine("- CPU socket = motherboard socket. RAM memory type = motherboard memory type; RAM quantity <= motherboard dimmSlots.");
        text.AppendLine("- The case must list the motherboard's form factor in supportedFormFactors.");
        text.AppendLine("- Air cooler: heightMm <= case maxCoolerHeightMm, and RAM heightMm <= the cooler's ramClearanceMm.");
        text.AppendLine("- AIO cooler: radiatorSizeMm must be in the case's supportedFrontRadiatorsMm; its radiatorThicknessMm is subtracted from the free GPU length.");
        text.AppendLine("- GPU lengthMm <= case maxGpuLengthMm (minus the AIO radiator thickness).");
        text.AppendLine("- M.2 drives <= motherboard m2Slots; an M.2 slot in use disables its sharedSataPorts; SATA drives <= remaining SATA ports.");
        text.AppendLine("- The PSU must have the PCIe powerConnectors the GPU needs (a 16-pin socket can use an adapter from spare 8-pin cables, 150 W each).");
        text.AppendLine(
            $"- PSU power: P = CPU tdpW + GPU boardPowerW + {estimates.MotherboardW} W motherboard + {estimates.RamModuleW} W per RAM module"
            + $" + {estimates.M2SsdW} W per M.2 drive + {estimates.SataSsdW} W per SATA SSD + {estimates.HddW} W per HDD"
            + $" + {estimates.FanW} W per fan (cooler fans and case fans) + {estimates.AioPumpW} W for an AIO pump."
            + $" The PSU wattage must be at least P × {100 + policy.SafetyMarginPercent} / 100,"
            + $" and should leave {policy.WarningHeadroomPercent} % of the PSU free.");
        text.AppendLine();

        text.AppendLine("Answer with JSON only, exactly in this shape:");
        text.AppendLine(AnswerFormat);

        // ALL earlier answers, not only the last one: with only the last one the model "forgot" older problems and
        // went back to parts it had already been told do not fit (evaluation run 1, docs/ai/EVALUATION-run1.md).
        if (previous.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("Your previous answers were NOT accepted. Do not repeat any of these mistakes:");
            foreach (GenerationAttempt attempt in previous)
            {
                text.AppendLine($"Answer {attempt.Number}:");
                text.AppendLine(attempt.Answer);
                text.AppendLine($"Problems of answer {attempt.Number} found by the shop's system:");
                foreach (string problem in attempt.Problems)
                {
                    text.AppendLine($"- {problem}");
                }
            }
            text.AppendLine("Fix every problem and answer again with JSON only.");
        }

        return text.ToString();
    }
}

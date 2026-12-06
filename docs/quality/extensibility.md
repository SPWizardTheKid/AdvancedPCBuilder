# Extensibility — second quality attribute (bonus)

Claim: **a new compatibility rule is added without changing the engine, the existing rules or the existing tests.**
Demonstrated by adding rule **R9-GPU-CONNECTORS** (GPU power connectors), which the Stage 1 document (§3.4) listed as
"out of scope for the prototype, can be added in Stage 3 as a new `ICompatibilityRule` class without changing the engine".

## Quality scenario

| Part | Value |
|---|---|
| Source | A developer of the system |
| Stimulus | A new compatibility check is needed: the PSU must have the PCIe power connectors the GPU needs |
| Artifact | Core module: `CompatibilityEngine` and the rules R1–R8 + R2b |
| Environment | Design / build time; the system already in use (database with catalog rows written before the change) |
| Response | One new rule class + one registration line + the new optional data the rule reads; old data keeps working |
| Response measure | 0 lines changed in the engine, in `ICompatibilityRule`, `CompatibilityContext`, `PowerCalculator`, in the 9 existing rule files and in every pre-existing test file; all pre-existing tests pass unchanged; new tests for R9 pass |

## How the design makes it possible

- **Strategy + Open/Closed:** every rule is a class implementing `ICompatibilityRule`; `CompatibilityEngine` loops over
  whatever rules it receives and never names a rule (`Domain/Compatibility/CompatibilityEngine.cs`).
- **One rule list:** `CompatibilityRules.CreateDefault(power)` (`Domain/Compatibility/CompatibilityRules.cs`) is the only
  place that lists the rules. DI (`Api/CoreServices.cs`) and the unit tests (`TestEngine`) both build the engine from it,
  so a new rule is registered once and is automatically used by the application **and** by all scenario tests.
  The test `CreateDefault_HasExactlyOneRulePerRuleCode` fails if a rule code has no registered rule.
- **One context object:** rules receive `CompatibilityContext(Build, Policy)`, so a new rule does not change any
  signature.
- **Optional new data:** the new fields are optional parameters with default `null`
  (`GpuSpec(..., PowerConnectors? PowerConnectors = null)`, `PsuSpec(..., PowerConnectors? PowerConnectors = null)`).
  `null` means "unknown" and R9 then skips the check. Therefore existing constructor calls in code and tests compile
  unchanged, catalog rows and Redis entries written before R9 still deserialize, and no database migration is needed
  (specs are stored as JSON, decision D7).

## The change, step by step

Two git tags fix the range: `qa2-baseline` (commit "Stage 3 Phase 6 (A)": the single rule list, before R9 existed)
and `qa2-r9` (commit "Stage 3 Phase 6 (B)": R9 and its tests, nothing else). Later commits do not change this range.

| # | File | Change | Why it was needed |
|---|---|---|---|
| 1 | `Core/Domain/Compatibility/Rules/GpuPowerConnectorRule.cs` | **new** | The rule itself (formula in its XML comment) |
| 2 | `Core/Domain/Compatibility/CompatibilityRules.cs` | **+1 line** (`new GpuPowerConnectorRule()`, plus the comma on the line above) | Registration |
| 3 | `Core/Domain/Compatibility/RuleCodes.cs` | +1 constant `R9-GPU-CONNECTORS` | The list of rule codes clients and tests rely on |
| 4 | `Core/Domain/Components/PowerConnectors.cs` | **new** record `(EightPin, SixteenPin)` | The new data the rule compares |
| 5 | `Core/Domain/Components/GpuSpec.cs`, `PsuSpec.cs` | one optional parameter each | Where the new data lives |
| 6 | `Core/Application/ComponentSpecValidator.cs` | connector counts must not be negative (when given) | Admin input must not reach the rule with impossible values |
| 7 | `Infrastructure/SeedData.cs` | connector counts on seeded GPUs/PSUs, names show them | Demo data; chosen so every Stage 2 scenario keeps its result |
| 8 | `tests/.../Rules/GpuPowerConnectorRuleTests.cs`, `tests/.../Application/PowerConnectorValidationTests.cs`, `tests/.../GpuConnectorApiTests.cs` | **new** test files (20 tests) | Prove R9, its boundaries and its use through the API |

**Not changed:** `CompatibilityEngine`, `ICompatibilityRule`, `CompatibilityContext`, `PowerCalculator`, the 9 rule
classes, all pre-existing test files (including the fixtures `TestComponents`, `TestBuild`), the API endpoints and
contracts, `ComponentSpecSerializer`, the database schema and migrations, the cache decorators and the frontend
(it shows any rule's issue generically).

## Evidence

Reproduce (from the repository root):

```
git diff --stat qa2-baseline..qa2-r9
git diff --stat qa2-baseline..qa2-r9 -- src/AdvancedPCBuilder.Core/Domain/Compatibility/CompatibilityEngine.cs src/AdvancedPCBuilder.Core/Domain/Compatibility/ICompatibilityRule.cs src/AdvancedPCBuilder.Core/Domain/Compatibility/CompatibilityContext.cs src/AdvancedPCBuilder.Core/Domain/Compatibility/PowerCalculator.cs src/AdvancedPCBuilder.Core/Domain/Compatibility/Rules/ ":!src/AdvancedPCBuilder.Core/Domain/Compatibility/Rules/GpuPowerConnectorRule.cs"
git diff --stat --diff-filter=M qa2-baseline..qa2-r9 -- tests
dotnet test
```

Output of the first command:

```
 .../Application/ComponentSpecValidator.cs          |  14 ++
 .../Domain/Compatibility/CompatibilityRules.cs     |   3 +-
 .../Domain/Compatibility/RuleCodes.cs              |   3 +
 .../Compatibility/Rules/GpuPowerConnectorRule.cs   |  79 ++++++++++++
 .../Domain/Components/GpuSpec.cs                   |   3 +-
 .../Domain/Components/PowerConnectors.cs           |   9 ++
 .../Domain/Components/PsuSpec.cs                   |   3 +-
 src/AdvancedPCBuilder.Infrastructure/SeedData.cs   |  35 +++--
 .../GpuConnectorApiTests.cs                        | 119 +++++++++++++++++
 .../Application/PowerConnectorValidationTests.cs   |  39 ++++++
 .../Rules/GpuPowerConnectorRuleTests.cs            | 142 +++++++++++++++++++++
 11 files changed, 433 insertions(+), 16 deletions(-)
```

- Second command (engine, rule interface, context, power calculator, the 9 existing rules): **empty output** — no change.
- Third command (pre-existing test files that were modified): **empty output** — tests were only added.
- `dotnet test`: before R9 **220** tests (Core 112, Api 108), after R9 **240** (Core 127, Api 113), all green.
  The 220 pre-existing tests ran unchanged, now with R9 in the engine.

## Behaviour of R9 in the running system

Seeded catalog (techshop), S1 with the GPU replaced by `ts-gpu-425-300` (425 W, one 16-pin socket):

| PSU | R9 result | Reason |
|---|---|---|
| `ts-psu-600` (2 × 8-pin) | **Error**, actual 3, limit 2, difference 1 | an adapter for the 16-pin socket needs ⌈425 / 150⌉ = 3 spare 8-pin cables |
| `ts-psu-750` (4 × 8-pin) | **Warning**, actual 3, limit 4 | works with the adapter |

Verified with `docker compose up --build` (PostgreSQL + Redis) on a fresh database. On a database seeded **before** R9
the same request returns no R9 issue: those rows have no connector data (`"powerConnectors": null`), which shows that
old data keeps working. Re-seed with `docker compose down -v` (deletes the database volume) or let an Admin add the
connector counts with `PUT /api/components/{id}`.

## Known limits of R9

- Components without connector data are not checked (by design: the field is optional).
- The adapter estimate uses 150 W per 8-pin cable and the GPU's full board power (the 75 W from the PCIe slot is not
  subtracted), so it is on the safe side.
- Daisy-chained cables (two 8-pin plugs on one cable) are counted as separate connectors; 6-pin GPU sockets count as
  8-pin (PSU cables are 6+2).

## After the evidence range

The closing Phase 6 commit (after `qa2-r9`) added only documentation and a demo convenience: the "R9 demo" button
on the Check page (`frontend/src/buildForm.ts`, one preset = S1 with `ts-gpu-425-300` on `ts-psu-600`). The rule works
the same without it; it only saves choosing two dropdowns during the live demo.

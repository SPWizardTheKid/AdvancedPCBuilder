# Project context — AdvancedPCBuilder (state after Stage 2)

Handoff document for planning Stage 3 in a fresh session. It describes only what exists in this
repository at commit `45d560c` (branch `main`, in sync with `origin/main`). Stage 2 is finished and was graded
(the student reports full marks).

Read together with:

| File | What it is |
|---|---|
| `docs/PSP_Kursinis_1etapas_v2.md` (+ `.pdf`) | Stage 1 design document (Lithuanian). Source of truth for rules, formulas, scenarios, quality attribute, target architecture |
| `docs/STAGE2_PLAN.md` | Stage 2 implementation plan; all phases 0–6 ticked |
| `docs/DECISIONS.md` | Deviations from the Stage 1 document (D1–D11) — feeds the Stage 3 "what changed and why" section |
| `docs/AI_LOG.md` | Per-phase log of AI-generated work and decisions |
| `README.md` | How to run/test, API, sample data, demo steps |
| `CLAUDE.md` | Agent rules **written for Stage 2** (scope, conventions, workflow). Its "OUT OF SCOPE — Stage 3" list is exactly what Stage 3 now has to address, so CLAUDE.md must be revised before Stage 3 work starts |

---

## 1. The system

**One sentence (Stage 1 §1):** a multitenant SaaS platform for PC builders and shops that automatically checks
physical and electrical compatibility of selected PC components.

**Stage 1 function list (§2):**

| Function | Type | Status after Stage 2 |
|---|---|---|
| Registration and settings (shop creates an account, manages its cart and markups) | Auxiliary | Not implemented |
| Build assembly (user picks components from a list) | Auxiliary | Implemented as API + demo page dropdowns + saved builds CRUD |
| Compatibility and constraint check (dimensions, power, RAM, M.2/SATA rules) | **Core module** | Implemented (R1–R8 + R2b) |
| AI build generator (budget + purpose → initial build, validated by the engine) | Auxiliary (AI) | Not implemented |

Out of scope for the whole course (Stage 1 §2): real payment processing, physical delivery tracking.

## 2. Tech stack (as built)

- .NET 10 (`net10.0`), C#, ASP.NET Core Minimal APIs. `global.json` pins SDK `10.0.404`, `rollForward: latestFeature`.
- EF Core 10 + SQLite file database (`EnsureCreated()`, no migrations).
- OpenAPI (`Microsoft.AspNetCore.OpenApi`) + Scalar UI at `/scalar`.
- xUnit tests; `Microsoft.AspNetCore.Mvc.Testing` (`WebApplicationFactory`) for API tests.
- One static page `wwwroot/index.html` (vanilla JS + inline CSS, no build step, no external scripts).

NuGet packages (exact versions):

| Project | Packages |
|---|---|
| Core | none (by rule) |
| Infrastructure | `Microsoft.EntityFrameworkCore.Sqlite` 10.0.15 |
| Api | `Microsoft.AspNetCore.OpenApi` 10.0.15, `Scalar.AspNetCore` 2.21.0 |
| Core.Tests | `xunit` 2.9.3, `xunit.runner.visualstudio` 3.1.4, `Microsoft.NET.Test.Sdk` 17.14.1, `coverlet.collector` 6.0.4 |
| Api.Tests | same as Core.Tests + `Microsoft.AspNetCore.Mvc.Testing` 10.0.15 |

Commands: `dotnet build`, `dotnet test` (96 tests: 75 Core + 21 Api), `dotnet run --project src/AdvancedPCBuilder.Api`
(http://localhost:5080; `/` demo page, `/scalar` API reference, `/health`, `/openapi/v1.json`).

## 3. Solution structure and dependency rules

```
AdvancedPCBuilder.slnx
src/
  AdvancedPCBuilder.Core/            no package references; Nullable on; TreatWarningsAsErrors
    Domain/Components/               spec records + enums (FormFactor, MemoryType, StorageInterface, ComponentType)
    Domain/Build/                    BuildSpecification, StorageItem
    Domain/Compatibility/            ICompatibilityRule, CompatibilityEngine, CompatibilityIssue, CompatibilityReport,
                                     CompatibilityStatus, Severity, RuleCodes, PowerEstimates, PowerCalculator
    Domain/Compatibility/Rules/      9 rule classes
    Application/                     ports (IComponentCatalog, IBuildRepository, ITenantContext), BuildRequest,
                                     BuildResolver, CompatibilityCheckService, BuildService, SavedBuild,
                                     CatalogComponent, ValidationErrors, ValidationResult<T>
  AdvancedPCBuilder.Infrastructure/  AppDbContext, Entities/ (TenantEntity, ComponentEntity, SavedBuildEntity, ITenantOwned),
                                     ComponentSpecSerializer, EfComponentCatalog, EfBuildRepository, SeedData,
                                     FixedTenantContext, JsonDefaults, DependencyInjection (AddInfrastructure)
  AdvancedPCBuilder.Api/             Program.cs, CoreServices.cs (AddCore), Tenancy/, Endpoints/, Contracts/,
                                     appsettings.json, Properties/launchSettings.json, demo.http, wwwroot/index.html
tests/
  AdvancedPCBuilder.Core.Tests/      Fixtures/, Rules/, Engine/, Scenarios/, Application/
  AdvancedPCBuilder.Api.Tests/       ApiFactory, CompatibilityApiTests, TenantIsolationTests, DbContextIsolationTests,
                                     UiPageTests, Fixtures/TestRequests
docs/                                PSP_Kursinis_1etapas_v2.md/.pdf, STAGE2_PLAN.md, DECISIONS.md, AI_LOG.md, this file
```

Dependencies point inward: Api → Infrastructure → Core; Api → Core. Core depends on nothing.
Project references: Infrastructure→Core; Api→Infrastructure+Core; Core.Tests→Core; Api.Tests→Api+Core+Infrastructure.

Conventions in force (CLAUDE.md): English identifiers, comments, commit messages, rule messages and README;
`record`/`sealed record` for specs and results, `sealed class` for services; integer math only for mm and W;
each rule class has an XML doc comment with its formula and code; tests assert codes, severities, statuses and numbers,
not message text (one exception: `CoolerTallerThanCaseLimit_MessageContainsTheNumbers`); power is computed only in
`PowerCalculator`; endpoints are thin.

## 4. Core module — compatibility engine

### Component specs (`Domain/Components`)
| Record | Fields |
|---|---|
| `CpuSpec` | `Socket` (string), `TdpW` |
| `MotherboardSpec` | `FormFactor`, `Socket`, `MemoryType`, `DimmSlots`, `SataPorts`, `M2Slots` (ordered list of `M2SlotSpec(Name, SharedSataPorts)`) |
| `RamSpec` | `MemoryType`, `HeightMm` (one module; quantity is in the build) |
| `GpuSpec` | `LengthMm`, `BoardPowerW` |
| `CoolerSpec` (abstract, `FanCount`) | `AirCoolerSpec(HeightMm, RamClearanceMm, FanCount)`, `AioCoolerSpec(RadiatorSizeMm, RadiatorThicknessMm, FanCount)` |
| `CaseSpec` | `SupportedFormFactors`, `MaxCoolerHeightMm`, `MaxGpuLengthMm`, `SupportedFrontRadiatorsMm` |
| `PsuSpec` | `Wattage` |
| `StorageSpec` | `Interface` (M2 / SataSsd / Hdd) |

All derive from `abstract record ComponentSpec`. Specs carry no ID or name (those live in `CatalogComponent`).
Rules distinguish coolers by pattern matching (`build.Cooler is AirCoolerSpec air`).

### Engine
- `BuildSpecification(Cpu, Motherboard, Ram, RamQuantity, Gpu?, Cooler?, Case, Psu, Storage, CaseFanCount)` is the only
  engine input. `Gpu`/`Cooler` null → their rules are skipped and they add 0 W.
- `ICompatibilityRule { string Code; IEnumerable<CompatibilityIssue> Evaluate(BuildSpecification) }` — Strategy pattern;
  rules use `yield return`/`yield break`, so a rule can return 0, 1 or 2 issues.
- `CompatibilityEngine` runs **all** rules (never stops at the first error), keeps issues in rule registration order,
  returns `CompatibilityReport(Status, RequiredPsuWatts, Issues)`.
- Status: any Error → `Rejected`; else any Warning → `ApprovedWithWarnings`; else `Approved`.
- `CompatibilityIssue(RuleCode, Severity, Message, Actual?, Limit?, Difference?)`; warnings carry Actual/Limit but no Difference.

### Power (`PowerCalculator` + `PowerEstimates`)
```
P = cpu.TdpW + MotherboardW + RamModuleW × ramQty + gpu.BoardPowerW
    + Σ storage (M2SsdW | SataSsdW | HddW) × qty + FanW × (cooler fans + case fans) + (AIO ? AioPumpW : 0)
required = (P × (100 + SafetyMarginPercent) + 99) / 100        // integer ceiling
```
`PowerEstimates` has no defaults in code; values come from `appsettings.json` section `PowerEstimates`
(50 / 5 / 8 / 5 / 10 / 3 / 5, margin 20, headroom 10). Global — the same for every tenant. The app throws at startup
if the section or the connection string is missing.

### Rules (registration order = report order)
| Code | Class | Logic | Severity |
|---|---|---|---|
| R1-FORM-FACTOR | `FormFactorRule` | `mb.FormFactor ∈ case.SupportedFormFactors` | Error |
| R2-COOLER-HEIGHT | `CoolerHeightRule` | air only: `HeightMm ≤ case.MaxCoolerHeightMm` | Error |
| R2b-RADIATOR-MOUNT | `RadiatorMountRule` | AIO only: `RadiatorSizeMm ∈ case.SupportedFrontRadiatorsMm` | Error |
| R3-GPU-LENGTH | `GpuLengthRule` | GPU only: `LengthMm ≤ case.MaxGpuLengthMm − (AIO ? RadiatorThicknessMm : 0)` | Error |
| R4-SOCKET | `SocketRule` | `cpu.Socket = mb.Socket` | Error |
| R5-PSU-POWER | `PsuPowerRule` | `required > Wattage` → Error; else `required × 100 > Wattage × (100 − headroom)` → Warning | Error / Warning |
| R6-RAM-TYPE | `RamTypeRule` | type mismatch → Error; `ramQty > DimmSlots` → Error (two separate issues possible) | Error |
| R7-RAM-CLEARANCE | `RamClearanceRule` | air only: `ram.HeightMm ≤ RamClearanceMm` | Error |
| R8-M2-SATA | `M2SataSharingRule` | m2Count > slots → Error and stop; fill slots in order; disabled = ∪ SharedSataPorts of occupied slots; available = SataPorts − disabled; sataCount > available → Error; else disabled ≠ ∅ → Warning | Error / Warning |

Equality at a limit is always allowed (`≤`). Rule messages are English (D11), e.g.
`"CPU cooler height 170 mm exceeds the case limit of 165 mm (over by 5 mm)."`

Explicitly out of scope of the rules in Stage 1 §3.4 ("may be added in Stage 3 as new `ICompatibilityRule` classes
without changing the engine"): PCIe bandwidth / lane counting and x16→x8 sharing, PCIe generation compatibility;
detailed transient spike modelling (approximated by the 20 % margin); GPU power connectors (8-pin / 12VHPWR) and PSU
connector count; RAM speed / QVL; rear / top radiator mounting.

### Scenarios (Stage 1 §3.5, all covered by `Core.Tests/Scenarios/ScenarioTests.cs`)
| Scenario | Expected |
|---|---|
| S1 normal | Approved, P = 345, required 414, no issues |
| S2 AIO 240 (52 mm) + GPU 308 mm | Approved, P = 425, required 510 (R7 skipped for AIO) |
| S2 pair (GPU 309 mm) | Rejected, R3 309 / 308 / diff 1 |
| S3 PSU boundary | ApprovedWithWarnings, P = 625, required 750 = PSU 750, one R5 Warning |
| S3 pair (GPU 426 W) | Rejected, required 752, R5 diff 2 |
| S4 E-ATX in Mini-ITX case | Rejected, only R1 |
| S5 56 mm RAM under tower cooler (clearance 32), cooler 165 in 165 case | Rejected, R7 56 / 32 / 24, no R2 |
| S6a / S6b 2 M.2 + 5 / 4 SATA drives | Rejected R8 / ApprovedWithWarnings R8 |
| S7 | Rejected, required 600: R2 diff 5 and R5 diff 150 |
| S7 fixed (cooler 155 dual, PSU 750) | Approved, required 600 |

## 5. Application layer (`Core/Application`)

- Ports: `IComponentCatalog` (`FindByIdsAsync`, `ListAsync(type?)`, `FindAsync`), `IBuildRepository`
  (List / Find / Add / Update / Delete), `ITenantContext { TenantId }`. Ports take no tenant parameter —
  implementations always work on the current tenant.
- `BuildRequest(CpuId?, MotherboardId?, Ram?, GpuId?, CpuCoolerId?, CaseId?, PsuId?, Storage?, CaseFans = 0)` with
  `ComponentQuantity(Id?, Quantity)`. All nullable so missing fields become 400 validation errors.
  Required: cpuId, motherboardId, ram, caseId, psuId. Optional: gpuId, cpuCoolerId, storage, caseFans (0–10).
- `BuildResolver`: validates shape (required IDs, quantities ≥ 1, caseFans 0–10), loads all IDs in one catalog call,
  checks each ID exists in the tenant's catalog and has the right type, collects **all** errors keyed by JSON field
  (`cpuId`, `ram.quantity`, `storage[1].id`); any error → no `BuildSpecification`, rules never run.
  Unknown ID and other tenant's ID give the same message `Component '<id>' was not found.`
- `ValidationResult<T>`: value or errors. A Rejected build is a valid result, not a validation error.
- `CompatibilityCheckService`: resolve → engine.
- `BuildService`: saved builds CRUD; create/update re-run the check and store the report; name required, ≤ 100 chars;
  update checks "not found" before validation (another tenant's ID → always 404, never 400).
- `SavedBuild(Id, Name, Request, Report, UpdatedAt)` — no TenantId (the data layer owns it).

## 6. Persistence and multitenancy (`Infrastructure`)

Tables (`AppDbContext`, created with `EnsureCreated()`):

| Table | Key | Columns | Tenant-owned |
|---|---|---|---|
| `Tenants` | `Id` | `Name` | no (no query filter) |
| `Components` | (`TenantId`, `Id`) | `Type` (string), `Name`, `SpecJson` | yes |
| `SavedBuilds` | `Id` (Guid) | `TenantId` (indexed, concurrency token), `Name`, `RequestJson`, `ReportJson`, `UpdatedAt` (DateTimeOffset) | yes |

- Specs are a JSON column (D7), camelCase + enum strings; `ComponentSpecSerializer` maps `Type` → spec record;
  coolers store `"kind": "Air" | "Aio"`.
- Isolation is enforced in the data layer:
  1. **Global query filters** on `Components` and `SavedBuilds`: `TenantId == current tenant`.
  2. **SaveChanges guard** (`ApplyTenantGuard`, both `SaveChanges` overloads): no tenant → throw; Added → stamp
     current TenantId (throw if a different one is set); Modified/Deleted → original and current TenantId must equal
     the current tenant, otherwise throw `InvalidOperationException`.
  3. `SavedBuilds.TenantId` is a **concurrency token**, so UPDATE/DELETE SQL includes `AND TenantId = @original`.
  - Repositories use `FirstOrDefaultAsync`, not `DbSet.FindAsync` (which can skip filters for tracked entities).
- `SeedData.InitializeAsync(options, engine)`: per tenant, a context with `FixedTenantContext`, `EnsureCreatedAsync`,
  idempotent (skips existing tenants); seeded builds are checked by the real engine.
- Seeded tenants: `techshop` "TechShop UAB" (29 components, `ts-` IDs, build `11111111-1111-1111-1111-111111111111`
  "Biuro PC" = S1) and `pcmeistrai` "PC Meistrai MB" (10 components, `pm-` IDs, build
  `22222222-2222-2222-2222-222222222222` "Dirbtuvių PC" = S1 with ATX board). Full catalog: README / STAGE2_PLAN §4.
- DB file: `src/AdvancedPCBuilder.Api/advancedpcbuilder.db` (git-ignored; delete to reset).

## 7. API (`AdvancedPCBuilder.Api`)

- Pipeline: exception handler (keeps 400 for `BadHttpRequestException`) → status code pages → default/static files
  (`/` → `wwwroot/index.html`, no tenant needed) → `TenantResolutionMiddleware` → OpenAPI, Scalar, `/health` → endpoints.
- Tenant: `/api/*` requires `X-Tenant-Id`; missing or not in `Tenants` → 401 ProblemDetails. `HttpTenantContext` is
  scoped and registered both as itself (middleware sets it) and as `ITenantContext` (DbContext reads it) — decision D6.
- DI (`CoreServices.AddCore`): `PowerEstimates`, `PowerCalculator`, the 9 rules and `CompatibilityEngine` as singletons;
  `BuildResolver`, `CompatibilityCheckService`, `BuildService` scoped. `AddInfrastructure(connectionString)` registers
  the DbContext and the two repositories (scoped).
- JSON: camelCase, enums as strings. DTOs in `Contracts/` (`CompatibilityReportResponse` maps `RuleCode` → `"rule"`
  to match Stage 1 §3.1; `ComponentResponse.Specs` typed `object`; `SaveBuildRequest`, `SavedBuildResponse`).
- `TenantHeaderOperationTransformer` documents the header in OpenAPI only.

| Method | Route | Result |
|---|---|---|
| POST | `/api/compatibility/check` | 200 report (also Rejected); 400 validation |
| GET | `/api/components?type=` | 200 tenant's components; 400 unknown type |
| GET | `/api/components/{id}` | 200 / 404 |
| GET | `/api/builds` | 200 tenant's builds (ordered by name) |
| GET | `/api/builds/{id}` | 200 / 404 |
| POST | `/api/builds` `{ name, request }` | 201 + Location / 400 |
| PUT | `/api/builds/{id}` | 200 re-checked / 404 / 400 |
| DELETE | `/api/builds/{id}` | 204 / 404 |
| GET | `/health` | 200, no tenant |

404 bodies are identical for unknown and other-tenant IDs (`ApiProblems.NotFound`).

- `demo.http`: ready-made requests for every demo step (REST Client format).
- `wwwroot/index.html`: tenant select, component dropdowns loaded from `/api/components?type=`, storage quantities,
  case fans, presets S1 / S7 / S7 fixed, result panel (status, required W, issues, browser-measured response time,
  raw JSON). No compatibility logic in the page; API data inserted with `textContent` only.
- `launchSettings.json`: single http profile, port 5080, opens `/`.

## 8. Tests (96, all green)

| Project / class | Count | Covers |
|---|---|---|
| Core.Tests `Rules/*` | 34 | each rule: pass, fail with numbers, skipped cases; paired boundary tests (at limit / +1) |
| Core.Tests `Scenarios/ScenarioTests` | 11 | S1–S7 incl. pairs and S7 fixed |
| Core.Tests `Engine/*` | 10 | status mapping, all rules run in order, RequiredPsuWatts; PowerCalculator (S1 345/414, margin 25 % → 432, AIO, no GPU/cooler, storage) |
| Core.Tests `Application/*` | 20 | BuildResolver validation (incl. caseFans theory −1/0/10/11), CompatibilityCheckService, BuildService |
| Api.Tests `CompatibilityApiTests` | 3 | S1 200 Approved 414; S7 200 Rejected R2+R5; missing cpuId 400 |
| Api.Tests `TenantIsolationTests` | 10 | cross-tenant list/GET/PUT/DELETE → 404 and data unchanged; ts- IDs as pcmeistrai → 400; no/unknown tenant → 401 |
| Api.Tests `DbContextIsolationTests` | 7 | query filters and SaveChanges guard directly on `AppDbContext` |
| Api.Tests `UiPageTests` | 1 | `/` serves the page without a tenant header |

Test infrastructure: Core.Tests fixtures `TestComponents` (same numbers as the seed), `TestBuild` (fluent builder from
S1), `TestEngine` (builds the engine with all 9 rules without DI), fake catalog/repository. `ApiFactory`
(`WebApplicationFactory<Program>`) uses a unique **temp SQLite file** per test class (in-memory SQLite would vanish
between per-request connections), seeded by the normal startup code, deleted on dispose.

## 9. Recorded deviations (`docs/DECISIONS.md`)

| # | Stage 1 said | Stage 2 does |
|---|---|---|
| D1 | PostgreSQL | SQLite via EF Core |
| D2 | Redis cache | No cache |
| D3 | Docker, `docker compose up` | `dotnet run` |
| D4 | React + TypeScript UI | API + Scalar + single static HTML page |
| D5 | AI build generator | Not implemented |
| D6 | Tenant from authentication | Tenant from `X-Tenant-Id` header |
| D7 | — | Per-tenant catalog, specs as JSON column |
| D8 | — | `EnsureCreated()` instead of migrations |
| D9 | .NET 8 | .NET 10 |
| D10 | — | `global.json` pins SDK 10.0.404 |
| D11 | Lithuanian rule messages | English rule messages |

## 10. What the project documents leave for Stage 3

Collected from `README.md` ("Stage 3 scope"), `CLAUDE.md` ("OUT OF SCOPE — Stage 3"), `STAGE2_PLAN.md` §0 and
`DECISIONS.md`. The official Stage 3 requirements text is **not** in the repository.

- STAGE2_PLAN §0: the requirements name these as Stage 3: quality-attribute evidence, login and roles, per-tenant
  configuration, containerized launch.
- PostgreSQL instead of SQLite, with EF Core migrations instead of `EnsureCreated()` (D1, D8).
- Docker / docker compose, one-command launch (D3; Stage 1 §5, §7).
- Redis cache for component specs (D2) and performance evidence (load testing with k6 or NBomber).
- Authentication, login, users, roles — tenant from authentication instead of the header (D6).
- Per-tenant configuration (custom margins, markups, settings); self-service tenant registration, cart, prices, markups
  (Stage 1 "Registration and settings").
- React + TypeScript frontend (D4).
- AI build generator: user enters budget and purpose, an LLM proposes a build that the engine validates (D5; Stage 1 §6, §7).
- Rules listed as out of prototype scope in Stage 1 §3.4 (see §4 above).
- Cloud deployment, CI pipelines, mobile app are also in CLAUDE.md's out-of-scope list.
- "What changed and why" section, fed by `DECISIONS.md`.

### Quality attribute (Stage 1 §4) — to be proven in Stage 3
- Attribute: **performance**.
- Scenario: 500 concurrent requests to the compatibility check API, each a build of 8–10 components from random tenants.
- Success criterion: p95 response time < 200 ms; 0 % failed requests (HTTP 500 / timeouts).
- Planned design: stateless architecture; engine is pure computation without I/O (already true: it receives resolved
  specs); component specs kept in fast memory (cache) so checks do not hit the database.
- Verification: automated load test (k6 or NBomber) reporting p50 / p95 / p99 and error rate, measured **with and
  without** the cache.
- Stated cost: more server RAM, and cache invalidation when a tenant changes its catalog.
- Stage 1 risk mitigation: add Redis only after the core works, behind the repository interface
  (in this code base: the `IComponentCatalog` port).

### Stage 1 target architecture (§5)
Frontend (React + TypeScript) → Backend API (ASP.NET Core) → compatibility engine and AI generator; AI → engine;
engine → cache (Redis), cache miss → PostgreSQL; API → PostgreSQL. The API checks authentication and resolves the tenant.
The database stores component specs, tenant settings, user accounts and saved builds.

## 11. Known loose ends in the repository

- `docs/AI_LOG.md` has 16 unfilled `<TODO student>` lines (review / verification for phases 0–6 plus the template).
- The list of the 9 rules exists twice: DI in `Api/CoreServices.cs` and `Core.Tests/Fixtures/TestEngine.cs`
  (Core.Tests build the engine without DI). A new rule must be added to both.
- Api.Tests duplicate the S1/S7 request fixtures from Core.Tests (test projects do not reference each other).
- CLAUDE.md says Api tests use in-memory SQLite; they actually use a temp SQLite file (reason in AI_LOG Phase 4).
  Not recorded in DECISIONS.md.
- `docs/AI_LOG.md` Phase 5/6 entries still mention `DEFENCE_NOTES.md`, which was deleted from the repo.
- Stage 1 §6 AI table has an unfilled cell for the Claude row ("užpildyti: ką pakeitėte / atmetėte").
- CLAUDE.md, README title and STAGE2_PLAN describe Stage 2; they need updating for Stage 3.

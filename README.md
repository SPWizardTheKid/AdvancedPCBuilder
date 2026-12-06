# AdvancedPCBuilder — Stage 2 prototype

A multitenant SaaS backend that checks whether a set of PC components is **physically and
electrically compatible**. The core module is a compatibility rule engine (rules R1–R8 + R2b from the
Stage 1 design, `docs/PSP_Kursinis_1etapas_v2.md` §3, plus R9 GPU power connectors added in Stage 3 without changing
the engine, see `docs/quality/extensibility.md`). Every check runs **all** rules and returns
one report:

```json
{
  "status": "Rejected",
  "requiredPsuWatts": 600,
  "totalPriceEur": 1761,
  "issues": [
    { "rule": "R2-COOLER-HEIGHT", "severity": "Error",
      "message": "CPU cooler height 170 mm exceeds the case limit of 165 mm (over by 5 mm).",
      "actual": 170, "limit": 165, "difference": 5 },
    { "rule": "R5-PSU-POWER", "severity": "Error",
      "message": "Required PSU power 600 W exceeds the selected PSU power 450 W (short by 150 W).",
      "actual": 600, "limit": 450, "difference": 150 }
  ]
}
```

Status: any Error → `Rejected`; otherwise any Warning → `ApprovedWithWarnings`; otherwise `Approved`.

Two shops (tenants) use the same backend. Each has its own component catalog and its own saved
builds; one shop can neither read nor change the other shop's data. Isolation is enforced in the
data layer (EF Core query filters + a SaveChanges guard), not by the UI.

## Prerequisites

| Tool | Version | Required? |
|---|---|---|
| Docker Desktop (WSL2 backend on Windows) with Docker Compose v2 | any recent | For the full system (PostgreSQL) |
| .NET SDK | **10.0.404** (pinned in `global.json`; any later 10.0.x SDK is also accepted) | For tests and the local SQLite run |
| Node.js (with npm) | 22.12 or newer (Vite 8 requires it) | Only to work on the frontend outside Docker (the Docker image builds it itself) |
| Git | any | To clone |
| VS Code + C# Dev Kit | any | Optional (editor) |
| VS Code REST Client extension | any | Optional (to run `demo.http`) |

Check: `docker compose version`, `dotnet --version` → `10.0.404` (or newer 10.0.x).

## Run the full system (Docker, PostgreSQL)

Once per machine, create `.env` (git-ignored) from `.env.example` with two random secrets —
paste these two lines into PowerShell (Windows PowerShell 5.1 or PowerShell 7) in the repository root:

```powershell
$key = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($key)
(Get-Content .env.example) -replace '^POSTGRES_PASSWORD=$', "POSTGRES_PASSWORD=$(-join ((48..57)+(97..122) | Get-Random -Count 24 | % {[char]$_}))" -replace '^JWT_SIGNING_KEY=$', "JWT_SIGNING_KEY=$([Convert]::ToBase64String($key))" | Set-Content .env
```

Or by hand: `copy .env.example .env` and fill in `POSTGRES_PASSWORD` (letters and digits only) and
`JWT_SIGNING_KEY` (random text of 32+ characters).

Then, from the repository root, **one command**:

```
docker compose up --build -d
```

It starts `postgres` (with a health check and a named volume) and `redis` (cache, not persisted), then the
one-shot `migrator` (the API image with `--migrate`: applies the EF Core migrations, seeds the demo tenants,
exits), then `api` and `web`.
Open **http://localhost:8080** — the React frontend, served by nginx (`web`), the only port published on the host.
nginx passes `/api`, `/scalar` (API reference), `/openapi` and `/health` on to the API, so the same address also works
as `@baseUrl` in `demo.http`.

- Logs: `docker compose logs -f api` · status: `docker compose ps -a` (migrator shows `Exited (0)`)
- Database GUI: PostgreSQL is on `localhost:5432`, database and user `advancedpcbuilder`, password from `.env`
  (or `docker compose exec postgres psql -U advancedpcbuilder`)
- Stop: `docker compose down` (data is kept) · reset the database: `docker compose down -v`
- Statelessness: every response has the header `X-Instance-Id` (container host name), shown in the frontend's result
  panel next to the response time. Run `docker compose up -d --scale api=2` and wait about 10 seconds (the new
  instance has to start, and nginx looks the API addresses up every 5 s): from then on nginx sends the requests to both
  API instances in turn, so consecutive checks show two different instance IDs, and the same login token is accepted by
  both — nothing about users or sessions is kept in the API's memory. `docker compose up -d --scale api=1` goes back
  to one. (Replacing the container, `docker compose up -d --force-recreate api`, shows the same.)
- Cache: after a check, `docker compose exec redis redis-cli --scan` lists one key per used component,
  `advancedpcbuilder:component:<tenant>:<id>`, and `advancedpcbuilder:settings:<tenant>`; an Admin change removes
  exactly the changed key, so the next check already uses the new data. Turn the cache off with `CACHE_ENABLED=false` in `.env` and `docker compose up -d`.

## Run locally (SQLite, no Docker)

From the repository root, once per machine, store a random JWT signing key (at least 32 characters)
in .NET user-secrets (kept in your user profile, never in the repository):

```
dotnet user-secrets set Jwt:SigningKey "<any random text of 32+ characters>" --project src/AdvancedPCBuilder.Api
```

Then:

```
dotnet run --project src/AdvancedPCBuilder.Api
```

Without the key the app stops at startup with a message saying how to set it. Optional, for the AI build generator
(without it only `POST /api/ai/generate` answers 503):

```
dotnet user-secrets set Ai:GeminiApiKey "<your Gemini API key>" --project src/AdvancedPCBuilder.Api
```

Demo users (password **`Demo123!`** for all of them — a public demo password, see D15 in `docs/DECISIONS.md`):

| User name | Tenant | Role |
|---|---|---|
| `admin@techshop` | techshop | Admin |
| `builder@techshop` | techshop | Builder |
| `admin@pcmeistrai` | pcmeistrai | Admin |
| `builder@pcmeistrai` | pcmeistrai | Builder |

The API listens on **http://localhost:5080** (`/scalar` — interactive API reference for every endpoint).

The frontend runs separately with the Vite development server, which passes `/api` on to port 5080
(Node.js needed; in a second terminal):

```
cd frontend
npm install
npm run dev
```

Open **http://localhost:5173**, log in as a demo user, choose components (or press a scenario S1 / S7 / S7 fixed / R9 demo,
techshop only), press **Check**, and see the status, required PSU watts, total price, the issues table, the response
time and the answering instance. The frontend only calls the API; all rules run on the server.

On the first start the database `src/AdvancedPCBuilder.Api/advancedpcbuilder.db` is created and
seeded with the two tenants, their catalogs, one saved build and two users each. A database created
before login existed has no `Users` table: delete it once (see "Reset the database").

## Test

```
dotnet test
```

Expected: **280 tests, all passing** — 147 in `AdvancedPCBuilder.Core.Tests` (rules incl. R9, engine, power
calculator with the tenant policy, scenarios S1–S7, request validation, login, settings and catalog
validation, total price, AI build generator with a scripted fake model) and 133 in `AdvancedPCBuilder.Api.Tests` (HTTP integration, login and tokens, tenant
isolation, per-tenant settings, Admin-only catalog management, password hashing, database provider from
configuration, PostgreSQL migrations up to date, demo password setting, cache decorators
and cache invalidation through the API, rule R9 with seeded and Admin-entered connector data, AI endpoint and Gemini client against fakes).
No test calls the real Gemini.
The tests use their own test signing key, so no user-secret is needed to run them. The API tests use their own temporary SQLite file per
test class, so they never touch the demo database, and they need neither Docker, PostgreSQL nor Redis
(the cache tests use an in-memory `IDistributedCache`).

The frontend has no test project of its own (it holds no compatibility logic); its check is the strict
TypeScript type check that runs before every production build: `cd frontend`, `npm install`, `npm run build`.

## Performance test (main quality attribute)

Spec §4: 500 concurrent compatibility checks (random valid 8–10-component builds of random tenants) must have
p95 < 200 ms and 0 % errors, measured with and without the cache. With Docker Desktop running and `.env` created,
from the repository root (about 3 minutes):

```
powershell -ExecutionPolicy Bypass -File perf/run-perf.ps1
```

It runs `perf/check-load.js` with k6 (Docker image, no install) against the compose system twice — cache off, then
on — and writes `docs/perf/no-cache.json`, `docs/perf/with-cache.json` and the generated report
**`docs/perf/RESULTS.md`** (machine and conditions, p50/p90/p95/p99, errors, verdict). A single run by hand:
`docker compose --profile perf run --rm k6 run /perf/check-load.js`.

## AI build generator (bonus)

Page **AI generator** (or `POST /api/ai/generate { "purpose": "Gaming PC", "budgetEur": 1300 }`): Gemini proposes a build
from the caller's shop catalog; the server checks every answer (JSON → the shop's IDs → compatibility engine → budget),
sends the problems back to the model, and returns **Accepted** (an engine-checked build with its report) or **Failed**
(no build; the reason for every answer), up to `Ai:MaxAttempts` answers. Needs `GEMINI_API_KEY` in `.env`
(free key: https://aistudio.google.com/apikey); without it the endpoint answers 503 and everything else works.

Evaluation on project examples (criteria K1–K4, every model answer's outcome), with the system running (about 20 min):

```
dotnet run --project tools/AdvancedPCBuilder.AiEval -- --repeat 3
```

It writes **`docs/ai/EVALUATION.md`** (generated) and `docs/ai/results.json`. Summary and interpretation of the runs
(criteria K1–K4, why K2 was not reached, when the result can be trusted): **[`docs/ai/README.md`](docs/ai/README.md)**.

## Configuration

Defaults are in `src/AdvancedPCBuilder.Api/appsettings.json`; any key can be overridden by an environment
variable with `__` instead of `:` (e.g. `Database__Provider`). `docker-compose.yml` sets them from `.env`.

| Key | Default | Meaning |
|---|---|---|
| `Database:Provider` | `Sqlite` (Docker: `Postgres`) | `Sqlite`: schema made by EnsureCreated on every start. `Postgres`: schema made by EF Core migrations, only when started with `--migrate` |
| `ConnectionStrings:Default` | `Data Source=advancedpcbuilder.db` (Docker: `Host=postgres;…`) | SQLite file (relative to the working directory) or PostgreSQL connection string |
| `Cache:Enabled` | `false` (Docker: `true`, `.env` `CACHE_ENABLED`) | Redis cache for tenant catalogs and settings; `false` → every request reads the database |
| `ConnectionStrings:Redis` | — (Docker: `redis:6379`) | Redis address; required when the cache is on |
| `Seed:DemoPassword` | `Demo123!` (env var `Seed__DemoPassword`, `.env` `DEMO_PASSWORD`) | Password of the 4 seeded users; used only when the database is first seeded |
| `Jwt:SigningKey` | — (secret: user-secrets or env var `Jwt__SigningKey`) | HMAC-SHA256 key for login tokens, ≥ 32 bytes |
| `Jwt:Issuer` / `Jwt:Audience` | `AdvancedPCBuilder` | Written into and checked in every token |
| `Jwt:LifetimeMinutes` | 60 | How long a token is accepted |
| `PowerEstimates:MotherboardW` | 50 | Estimated motherboard power, W |
| `PowerEstimates:RamModuleW` | 5 | Per RAM module, W |
| `PowerEstimates:M2SsdW` / `SataSsdW` / `HddW` | 8 / 5 / 10 | Per storage drive, W |
| `PowerEstimates:FanW` | 3 | Per fan (cooler fans + case fans), W |
| `PowerEstimates:AioPumpW` | 5 | AIO pump, W |
| `Ai:GeminiApiKey` | — (secret: user-secrets or env var `Ai__GeminiApiKey`, `.env` `GEMINI_API_KEY`) | Gemini key of the AI build generator; empty → `/api/ai/generate` answers 503 |
| `Ai:Model` | `gemini-3.5-flash-lite` (`.env` `GEMINI_MODEL`) | Gemini model (a fixed version, not a `-latest` alias) |
| `Ai:MaxAttempts` | 3 | Model answers tried per request (1–5) |
| `Ai:TimeoutSeconds` | 60 | Wait for one model answer (5–300 s) |

The app refuses to start if the provider is unknown, the connection string or the `PowerEstimates` section is missing,
`Cache:Enabled` is not `true`/`false`, or the cache is on without a Redis address
(otherwise every estimate would silently be 0 W). The power estimates are global, the same for every tenant.

The PSU **safety margin** (`required = ⌈P × (100 + margin) / 100⌉`, seeded 20 %) and the R5
**warning headroom** (warn when less than this % of the PSU is left, seeded 10 %) are **per-tenant
settings** stored in the database; a tenant's Admin changes them with `PUT /api/tenant/settings`.

**Reset the database:** stop the app, delete `src/AdvancedPCBuilder.Api/advancedpcbuilder.db`
(and `-shm`/`-wal` files if present), start again. It is re-created and re-seeded.

## HTTP API

Log in with `POST /api/auth/login` `{ "userName": "builder@techshop", "password": "Demo123!" }` →
`{ token, expiresAt, userName, tenantId, role }`. Every other `/api/*` request needs the header
`Authorization: Bearer <token>`; the tenant and role come only from that signed token.
Missing, invalid, changed or expired token → **401**. Wrong user name or password → **401** (same answer for both).

| Method | Route | Result |
|---|---|---|
| POST | `/api/auth/login` | 200 token (no token needed); 401 wrong user/password; 400 missing field |
| GET | `/api/auth/me` | 200 `{ userName, tenantId, role }` from the token |
| POST | `/api/compatibility/check` | 200 report + `totalPriceEur` with the tenant's prices (also for `Rejected` builds — that is a business result); 400 invalid input |
| GET | `/api/components?type=Cpu` | 200 the tenant's components with `priceEur` (`type` optional: Cpu, Motherboard, Ram, Gpu, Cooler, Case, Psu, Storage) |
| GET | `/api/components/{id}` | 200 / 404 |
| POST | `/api/components` | **Admin**: body `{ "id", "name", "type", "priceEur", "specs" }` → 201; 400 invalid; 409 ID already exists; Builder → 403 |
| PUT | `/api/components/{id}` | **Admin**: body `{ "name", "type", "priceEur", "specs" }` → 200 / 404 / 400; Builder → 403 |
| DELETE | `/api/components/{id}` | **Admin**: 204 / 404; 409 while a saved build uses it (the message names the builds); Builder → 403 |
| GET | `/api/tenant/settings` | 200 `{ safetyMarginPercent, warningHeadroomPercent }` of the caller's tenant |
| PUT | `/api/tenant/settings` | **Admin**: same body → 200; 400 out of range (margin 0–100, headroom 0–50); Builder → 403 |
| GET | `/api/builds` | 200 the tenant's saved builds |
| GET | `/api/builds/{id}` | 200 / 404 |
| POST | `/api/builds` | body `{ "name", "request" }` → 201 build with its report; 400 invalid |
| PUT | `/api/builds/{id}` | 200 re-checked build / 404 / 400 |
| DELETE | `/api/builds/{id}` | 204 / 404 |
| POST | `/api/ai/generate` | body `{ "purpose", "budgetEur" }` → 200 `{ status: Accepted / Failed, build, check, explanation, attempts }`; 400 invalid; 503 AI not configured / unavailable |
| GET | `/health` | 200 (no login needed) |

Another tenant's ID always gives the same 404 as an ID that does not exist. The `specs` JSON of a
component has the same shape in GET responses and in POST/PUT bodies (a cooler includes `"kind": "Air"` or `"Aio"`).

Request body for a check (required: `cpuId`, `motherboardId`, `ram`, `caseId`, `psuId`;
optional: `gpuId`, `cpuCoolerId`, `storage`, `caseFans` 0–10):

```json
{ "cpuId": "ts-cpu-65-am5", "motherboardId": "ts-mb-matx-am5",
  "ram": { "id": "ts-ram-ddr5-34", "quantity": 2 }, "gpuId": "ts-gpu-200-270",
  "cpuCoolerId": "ts-cool-air-155", "caseId": "ts-case-mid-360", "psuId": "ts-psu-600",
  "storage": [ { "id": "ts-ssd-m2-1tb", "quantity": 1 } ], "caseFans": 3 }
```

Ready-made requests for every demo step: [`src/AdvancedPCBuilder.Api/demo.http`](src/AdvancedPCBuilder.Api/demo.http)
(open in VS Code with REST Client and click "Send Request").

## Sample data (seeded on first start)

| Tenant ID | Name | Components | Saved build |
|---|---|---|---|
| `techshop` | TechShop UAB | 29, IDs start with `ts-` | `11111111-1111-1111-1111-111111111111` "Biuro PC" (scenario S1, Approved) |
| `pcmeistrai` | PC Meistrai MB | 10, IDs start with `pm-` | `22222222-2222-2222-2222-222222222222` "Dirbtuvių PC" (S1 with ATX board, Approved) |

Both tenants start with the spec PSU policy (margin 20 %, headroom 10 %). Every component has a
per-tenant price in whole euros (e.g. the same 65 W AM5 CPU costs 199 € at techshop and 209 € at pcmeistrai).

techshop catalog (the IDs encode the important numbers):

| Type | IDs |
|---|---|
| CPU | `ts-cpu-65-am5`, `ts-cpu-120-am5`, `ts-cpu-170-am5` (AM5, 65/120/170 W), `ts-cpu-65-lga1700` (LGA1700, 65 W) |
| Motherboard | `ts-mb-matx-am5`, `ts-mb-atx-am5` (DDR5, 4 DIMM, 6 SATA, M.2 slots M2_1 [–], M2_2 [shares SATA 5,6]); `ts-mb-eatx-am5` (8 SATA, M2_3 shares SATA 7,8) |
| RAM | `ts-ram-ddr5-34`, `ts-ram-ddr5-56` (DDR5, 34/56 mm), `ts-ram-ddr4-32` (DDR4, 32 mm) |
| GPU | `ts-gpu-<W>-<mm>`: `200-270`, `220-308`, `220-309`, `425-300`, `250-280` |
| Cooler | air: `ts-cool-air-155` (1 fan), `-155-dual`, `-160-dual`, `-165-tower` (RAM clearance 32 mm), `-170` (height in mm; clearance 40 mm unless noted); AIO: `ts-cool-aio-240` (52 mm thick) |
| Case | `ts-case-mid-360` (ATX/mATX/ITX, cooler ≤ 165, GPU ≤ 360, front radiators 240/280/360), `ts-case-itx` (ITX only, cooler ≤ 160, GPU ≤ 330, no radiator) |
| PSU | `ts-psu-450`, `ts-psu-600`, `ts-psu-750` |
| Storage | `ts-ssd-m2-1tb` (M.2), `ts-ssd-sata-1tb` (SATA SSD), `ts-hdd-4tb` (HDD) |

pcmeistrai has the same models under `pm-` IDs: `pm-cpu-65-am5`, `pm-mb-atx-am5`, `pm-mb-eatx-am5`,
`pm-ram-ddr5-34`, `pm-gpu-200-270`, `pm-cool-air-155`, `pm-case-mid-360`, `pm-case-itx`,
`pm-psu-600`, `pm-ssd-m2-1tb`.

## Demo steps

Steps 2–5 can be done in the frontend, or with `demo.http` (send the login requests L1 and L2 first;
request numbers in brackets) or Scalar (log in with `POST /api/auth/login`, then paste the token into the Bearer
authentication field).

1. `docker compose up --build -d` → open `http://localhost:8080` and log in as `builder@techshop`.
2. Tenant `techshop`, check **S7** (scenario button "S7"; `demo.http` #3): `ts-cpu-170-am5`,
   `ts-mb-atx-am5`, `ts-ram-ddr5-34`×2, `ts-gpu-250-280`, `ts-cool-air-170`, `ts-case-mid-360`,
   `ts-psu-450`, `ts-ssd-m2-1tb`×1, 2 case fans → **Rejected**: R2 cooler 5 mm too tall AND R5 PSU
   short by 150 W (required 600 W). Both errors are reported at once.
3. Swap the cooler to `ts-cool-air-155-dual` and the PSU to `ts-psu-750` (scenario "S7 fixed"; #4)
   → **Approved**, required 600 W.
4. Error cases: set CPU to "— select —" and press Check (#5) → **400** with `errors.cpuId`; or S4,
   an E-ATX board in a Mini-ITX case (#6) → **Rejected** with only R1-FORM-FACTOR. Logged in as a `pcmeistrai`
   user, the dropdowns show only `pm-` components, with pcmeistrai's prices.
   Roles: as `builder@techshop`, page **Settings** → Save → **403** from the server; as `admin@techshop` → saved.
5. Tenant isolation (#7–#15): logged in as `admin@pcmeistrai`,
   `GET /api/builds/11111111-1111-1111-1111-111111111111` (frontend: Saved builds → Open by ID) → **404**;
   `PUT` and `DELETE` → **404**;
   then as `builder@techshop` the same `GET` → 200, build "Biuro PC" unchanged. pcmeistrai using `ts-` IDs
   in a check → 400 "not found". No token → 401; adding `X-Tenant-Id: techshop` to a pcmeistrai
   request changes nothing (the tenant comes only from the token).
6. `dotnet test` → all green. Test names read like the scenarios, e.g.
   `S7_TooTallCoolerAndWeakPsu_IsRejectedWithBothErrors`, `PcMeistrai_UpdateTechShopBuild_Returns404_AndBuildIsUnchanged`.

## Project structure

```
src/
  AdvancedPCBuilder.Core/            no package references (no EF, no ASP.NET)
    Domain/Components/               component spec records (CpuSpec, CaseSpec, AirCoolerSpec, ...)
    Domain/Build/                    BuildSpecification (the resolved build the rules see)
    Domain/Compatibility/            ICompatibilityRule, CompatibilityRules (the one rule list), CompatibilityEngine,
                                     PowerCalculator, report types
    Domain/Compatibility/Rules/      one class per rule (R1 ... R8, R2b, R9)
    Application/                     BuildRequest, BuildResolver (validation), CompatibilityCheckService,
                                     BuildService, BuildGeneratorService + BuildPrompt (AI generator),
                                     ports IComponentCatalog / IBuildRepository / ITenantContext / IBuildSuggestionClient
  AdvancedPCBuilder.Infrastructure/  EF Core (PostgreSQL or SQLite): AppDbContext (tenant filters + guard), entities,
                                     EfComponentCatalog, EfBuildRepository, DatabaseOptions, DatabaseInitializer,
                                     SeedData, Migrations/ (PostgreSQL), CacheOptions, CachedComponentCatalog +
                                     CachedTenantSettingsStore (Redis cache decorators), GeminiBuildSuggestionClient
  AdvancedPCBuilder.Api/Dockerfile   multi-stage image (SDK build → ASP.NET runtime, non-root, port 8080)
docker-compose.yml, .env.example     postgres + redis + migrator + api + web (+ k6, profile perf); secrets only in the git-ignored .env
tools/AdvancedPCBuilder.AiEval/      AI evaluation (HTTP client of the running system, examples.json → docs/ai/EVALUATION.md)
perf/                                check-load.js (k6 load test), run-perf.ps1 (cache off + on → docs/perf/RESULTS.md)
  AdvancedPCBuilder.Api/             Minimal API: Program.cs, Endpoints/, Contracts/ (JSON DTOs),
                                     Auth/ (JWT options + issuer), Tenancy/ (tenant from token), demo.http
frontend/                            React + TypeScript (Vite, strict), no UI library: src/api.ts (JSON types + fetch),
                                     App.tsx (login state, pages), CheckPage, SavedBuildsPage, AiPage, SettingsPage, LoginPage;
                                     Dockerfile (Node build → nginx), nginx.conf (static files + /api round-robin)
tests/
  AdvancedPCBuilder.Core.Tests/      pure unit tests: Rules/, Engine/, Scenarios/, Application/
  AdvancedPCBuilder.Api.Tests/       WebApplicationFactory tests: API, tenant isolation, DbContext isolation, cache
docs/
  PSP_Kursinis_1etapas_v2.md         Stage 1 design (source of truth for the rules)
  STAGE2_PLAN.md                     implementation plan
  DECISIONS.md                       deviations from the Stage 1 design and why
  AI_LOG.md                          what was AI-generated per phase
```

Dependencies point inward: Api → Infrastructure → Core, Api → Core. Core depends on nothing.


# CLAUDE.md — AdvancedPCBuilder (university course project, Stage 3: final SaaS)

This file is loaded automatically in every session. Read it fully before doing anything.

## What this project is

A multitenant SaaS system that checks whether selected PC components are physically and
electrically compatible. The **core module** is the compatibility rule engine (rules R1–R8 + R2b).
Graded university course project ("Programų sistemų projektavimas"), **Stage 3 of 3** (final system).
The student must be able to **explain and modify any line of code live** during the defence,
so simplicity and readability beat cleverness everywhere.

- Stage 3 requirements (grading criteria): `docs/III-uzduoties-reikalavimai.pdf` (Lithuanian).
- Implementation plan with phases and checkboxes: `docs/STAGE3_PLAN.md` (source of truth for what to build now).
- Design spec (rules, formulas, scenarios, quality attribute): `docs/PSP_Kursinis_1etapas_v2.md` (Lithuanian; §3 core module, §4 quality attribute).
- State after Stage 2: `docs/PROJECT_CONTEXT.md`. `docs/STAGE2_PLAN.md` is historical.
- Architecture document (the Stage 3 template, filled in and renamed in Phase 9): `docs/ARCHITEKTUROS_DOKUMENTAS.md`.
- Stage 3 deadline: **2026-12-14** (live defence). The Stage 2 tests must still run and pass at the defence.

## Tech stack (fixed — do not change without asking)

- .NET 10 (`net10.0`, SDK pinned by `global.json`), C#, ASP.NET Core Minimal APIs
- EF Core 10: **PostgreSQL** in Docker (with EF Core migrations); **SQLite** for tests and the optional local
  `dotnet run` (`EnsureCreated()`). Provider chosen by configuration (`Database:Provider`).
- Authentication: own JWT (users table, PBKDF2 password hashes via built-in `Rfc2898DeriveBytes.Pbkdf2`),
  roles `Admin` and `Builder`; tenant comes from the token's `tenant_id` claim.
- Redis cache through `IDistributedCache` (decorator around the catalog port), switchable by `Cache:Enabled`.
- Docker + docker compose: one README command starts everything; all config from environment variables.
- Frontend: React + TypeScript (Vite) in `frontend/`, minimal, no UI library; served by nginx, which proxies `/api`.
- AI build generator: Gemini API over plain `HttpClient` (API key from env var).
- Load test: k6 (run through its Docker image). xUnit for tests, `Microsoft.AspNetCore.Mvc.Testing` for API tests.
- `Scalar.AspNetCore` + `Microsoft.AspNetCore.OpenApi` for the interactive API page.

Allowed NuGet packages: the ones already in the projects plus `Npgsql.EntityFrameworkCore.PostgreSQL`,
`Microsoft.EntityFrameworkCore.Design`, `Microsoft.AspNetCore.Authentication.JwtBearer`,
`Microsoft.Extensions.Caching.StackExchangeRedis`, `Microsoft.Data.Sqlite`,
`Microsoft.Bcl.Cryptography` (only as the security pin of decision D27, stable 10.0.x).
Allowed npm packages: `react`, `react-dom`, `vite`, `@vitejs/plugin-react`, `typescript`, `@types/react`, `@types/react-dom`.
**Ask before adding any other package.** Do NOT use: MediatR, AutoMapper, FluentValidation, FluentAssertions,
generic repository libraries, CQRS frameworks, ASP.NET Identity UI, UI component kits, state-management libraries.

## STAGE 3 SCOPE — what to build (details and order in `docs/STAGE3_PLAN.md`)

1. Login (JWT) and roles; tenant from the token; isolation still enforced in the data layer.
2. Per-tenant settings (PSU safety margin / warning headroom) that change the engine's result for that tenant only.
3. Admin catalog management with per-tenant prices; cache invalidation on catalog/settings changes.
4. PostgreSQL + migrations, Docker images, docker compose, configuration from environment variables, stateless API.
5. Redis cache + reproducible k6 performance test (500 concurrent checks, p95 < 200 ms, 0 % errors, with and without cache).
6. React + TypeScript frontend.
7. Bonus: extensibility (new rule R9 without changing the engine or existing rules); AI build generator (Gemini) with
   evaluation and handling of invalid answers. Cloud deployment only if the student decides so later.
8. README, DECISIONS, AI_LOG; the architecture document is written after implementation.

## OUT OF SCOPE — do NOT implement, scaffold, stub or "prepare"

- Self-service tenant registration, cart, markups, payments, delivery tracking
- Password reset, e-mail, OAuth/external identity providers, refresh tokens, user management UI
- Rules still marked out of scope in spec §3.4 other than R9 (PCIe lanes/bandwidth, transient spikes, RAM speed/QVL,
  rear/top radiators)
- CI pipelines, mobile app, Kubernetes; cloud deployment until the student asks for it

If something seems to require an out-of-scope item, STOP and ask the student. No TODO stubs or placeholder classes.

## Architecture rules

```
src/AdvancedPCBuilder.Core            (no package references, no EF, no ASP.NET)
  Domain/       component specs, BuildSpecification, rules, engine, report, PowerCalculator, policies
  Application/  ports (catalog, builds, tenant context, tenant settings, users, AI client), use-case services
src/AdvancedPCBuilder.Infrastructure  EF Core DbContext, entities, tenant filters, migrations, seed data,
                                      Redis cache decorators, Gemini client, implementations of Core ports
src/AdvancedPCBuilder.Api             Minimal API endpoints, authentication/authorization, DI wiring, Dockerfile
frontend/                             React + TypeScript (Vite), Dockerfile, nginx.conf
tests/AdvancedPCBuilder.Core.Tests    pure unit tests (no DB, no HTTP)
tests/AdvancedPCBuilder.Api.Tests     integration tests (WebApplicationFactory + temp SQLite file per test class)
perf/                                 k6 scripts; results in docs/perf/
```

- Dependencies point inward: Api → Infrastructure → Core; Api → Core. Core depends on nothing.
- Each rule is its own class implementing `ICompatibilityRule` (Strategy). The engine runs **all** rules.
- Endpoints are thin: parse → call an Application service → map result to HTTP.
- A rejected build is a business result: HTTP 200 with `status: "Rejected"`. Invalid input → 400 ProblemDetails.
  No/invalid token → 401. Authenticated but wrong role → 403. Other tenant's data → 404 (identical to "not found").
- Tenant isolation lives in the data layer (query filters + SaveChanges guard + concurrency token), never only in the UI.
- The API keeps no state between requests in process memory (no sessions, no in-process caches of tenant data).
- Secrets (JWT key, DB password, Gemini key) never in committed files; `.env.example` documents them.

## Coding conventions

- Identifiers, code comments, commit messages, rule messages, README: **English**.
  (The architecture document follows the Lithuanian template.)
- `record` / `sealed record` for immutable specs and results; `sealed class` for services.
- Nullable reference types on; warnings as errors in Core. Integer math only for mm, W and EUR.
- Every rule class has a short XML doc comment with its formula and code (e.g. `R5-PSU-POWER`).
- Tests assert rule codes, severities, statuses and numbers, not message strings.
- No duplicated logic: power calculation lives only in `PowerCalculator`.
- TypeScript: `strict` on, plain `fetch`, no compatibility logic in the frontend.

## Workflow rules for the agent

Work **one phase at a time** from `docs/STAGE3_PLAN.md`. At the end of each phase:

1. Run `dotnet build` (0 warnings) and `dotnet test` (all green); plus `npm run build` for frontend phases and
   `docker compose up --build` for container phases.
2. Draft the phase entry in `docs/AI_LOG.md` (Stage 3 section): generated files, key decisions, tests.
3. STOP and give the student a short explanation of what was built plus **numbered suggestions/questions** about the
   implementation.
4. After the student answers: apply requested changes, then complete the AI_LOG entry — each question, the student's
   decision and short reasoning, and **where code was changed and where it was kept as generated**.
5. Tick the phase checkboxes in `docs/STAGE3_PLAN.md`, commit `Stage 3 Phase N: <summary>`. Wait for "continue".

- Do not `git push` unless the student asks.
- Any deviation from the Stage 1 document → record it in `docs/DECISIONS.md` (feeds "what changed and why").
- If a spec number or scenario looks inconsistent, stop and ask; do not silently "fix" the spec.

## Commands

```
dotnet build
dotnet test
dotnet run --project src/AdvancedPCBuilder.Api      # local, SQLite, http://localhost:5080
cd frontend; npm install; npm run dev               # local frontend, http://localhost:5173 (proxies /api to 5080)
cd frontend; npm run build                          # strict type check + production build
docker compose up --build -d                        # full system (after copying .env.example to .env), http://localhost:8080
```

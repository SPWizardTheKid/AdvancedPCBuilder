# Decisions — deviations from the Stage 1 document

Every deliberate difference between `docs/PSP_Kursinis_1etapas_v2.md` (Stage 1) and the Stage 2 prototype.
This list feeds the Stage 3 "what changed and why" section.

| # | Stage 1 said | Stage 2 does | Why |
|---|---|---|---|
| D1 | PostgreSQL | SQLite file DB via EF Core | One-command start without installing a DB server; containerized launch (and PostgreSQL) is Stage 3 per requirements. EF Core keeps the switch small. |
| D2 | Redis cache | No cache | Cache only serves the performance quality attribute, which is proven in Stage 3. |
| D3 | Docker, `docker compose up` | `dotnet run` | Requirements move containerized launch to Stage 3. |
| D4 | React + TypeScript UI | API + Scalar page (+ optional single static HTML page) | Requirements: simple UI/API is enough. |
| D5 | AI build generator | Not implemented | Auxiliary feature, not the core module. Stage 3. |
| D6 | Tenant from authentication | Tenant from `X-Tenant-Id` header | Login/roles are Stage 3; isolation is still enforced in the data layer. |
| D7 | — | Each tenant has its own component catalog; specs stored as a JSON column | Specs are read whole by the engine and never queried by field; avoids 9 near-empty tables. |
| D8 | — | `EnsureCreated()` instead of migrations | Migrations will be introduced together with PostgreSQL in Stage 3. |
| D9 | .NET 8 | .NET 10 | .NET 8 reached end of support on 2026-11-10; .NET 10 is the current LTS. |
| D10 | — | `global.json` pins .NET SDK 10.0.404 (`rollForward: latestFeature`) | Reproducible builds: the dev machine also has a 10.0 preview SDK installed; the README can state one exact version. |
| D11 | Rule messages in Lithuanian (§3.5 examples; also STAGE2_PLAN §3) | Rule messages in English, same content and numbers as the spec examples (e.g. "CPU cooler height 170 mm exceeds the case limit of 165 mm (over by 5 mm).") | CLAUDE.md conventions require English user-facing messages. Tests assert codes and numbers, not texts, so the language does not affect behaviour. |
| D12 | — | API integration tests use a unique temporary SQLite **file** per test class (Stage 2 CLAUDE.md said in-memory SQLite) | The API opens a new connection per request; an in-memory SQLite database disappears with its connection. |

## Stage 3 — status of the Stage 2 deviations and new decisions

Stage 3 returns to the Stage 1 plan where Stage 2 had simplified it, and records the new choices.
The table says what the final system does compared with the Stage 1 document. D7, D9, D10, D11 and D12 stay in force unchanged.

| # | Stage 1 said | Final system (Stage 3) | Why / consequence |
|---|---|---|---|
| D1 | PostgreSQL | **Reverted to plan:** PostgreSQL in Docker with EF Core migrations. SQLite stays for automated tests and the optional local `dotnet run`; the provider is chosen by configuration (`Database:Provider`). | Containers make PostgreSQL free to start. Keeping SQLite for tests means the Stage 2 tests run without Docker. |
| D2 | Redis cache | **Reverted to plan:** Redis cache for component catalogs and tenant settings, switchable by `Cache:Enabled`. | Needed for the performance quality attribute and its with/without-cache comparison. |
| D3 | Docker, `docker compose up` | **Reverted to plan:** `docker compose up --build -d` starts the whole system; configuration from environment variables. | Stage 3 requirement. `dotnet run` (SQLite) is kept for development. |
| D4 | React + TypeScript UI | **Reverted to plan:** minimal React + TypeScript (Vite) frontend served by nginx; the Stage 2 static page is removed. | Student decision: keep the Stage 1 technology choice. |
| D5 | AI build generator | **Reverted to plan:** AI build generator using the **Gemini** API (Stage 1 did not name a provider). | Gemini has a free tier. The engine validates every AI proposal. |
| D6 | Tenant from authentication | **Reverted to plan:** own JWT login; tenant and role come from token claims; the `X-Tenant-Id` header is removed. | Stage 3 requires login and roles. Isolation stays in the data layer. |
| D8 | — | **Replaced:** EF Core migrations for PostgreSQL; `EnsureCreated()` only for SQLite (tests, local run). | Migrations were postponed until PostgreSQL. |
| D13 | — | Passwords hashed with PBKDF2 (`Rfc2898DeriveBytes.Pbkdf2`, built into .NET) instead of ASP.NET Core Identity | No extra package or Identity tables; the hashing code is short enough to explain line by line. |
| D14 | "Registration and settings": shop manages cart and markups | Per-tenant settings are the PSU safety margin and warning headroom (R5); components get per-tenant prices (EUR). No cart, markups or self-registration. | The setting changes the core module's result for one tenant only (Stage 3 criterion); prices are needed for the AI generator's budget. |
| D15 | — | Four seeded demo users (`admin@`/`builder@` + tenant ID) share the public password `Demo123!`, printed in the README; only PBKDF2 hashes are stored | Anyone (the examiner too) can try both roles of both tenants without setup. Acceptable only because there is no real user data; user management is out of scope. |
| D16 | — | The JWT signing key is never in a committed file: env var `Jwt__SigningKey` in Docker, `dotnet user-secrets` for local `dotnet run`; the API refuses to start without a key of ≥ 32 bytes. Tests use a fixed test-only key set in `ApiFactory`. | Stage 3 rule "secrets only in environment/config outside git". user-secrets is built into .NET (no package) and is read only in the Development environment. |
| D17 | — | In PostgreSQL mode the API never changes the schema at startup. A one-shot `migrator` container (same image, argument `--migrate`) applies the EF Core migrations and seeds, then exits; `api` starts only after it exited with code 0. SQLite (tests, local `dotnet run`) still creates and seeds the file on every start. | Several API instances starting together would otherwise race to migrate and seed the same database. Migrating becomes one visible deployment step. |
| D18 | — | One migration history, for PostgreSQL only (`Infrastructure/Migrations`, made with a design-time factory). SQLite keeps `EnsureCreated()`. A test (`PostgresMigrations_MatchTheCurrentModel`) fails when the model changes without a new migration. | Tests and the local run stay free of PostgreSQL; the test keeps the two schema paths from drifting apart. |
| D19 | — | Every response carries `X-Instance-Id` (the container host name). Statelessness is shown by replacing the API container (`docker compose up -d --force-recreate api`): the same token keeps working. The two-instance demo (`--scale api=2`) needs one entry point that spreads requests, which arrives with the nginx `web` container (Phase 5). | A fixed host port can be bound by only one container, and a host port range gave unpredictable ports after a re-create. |
| D20 | — | ASP.NET Core Data Protection keys stay inside each container (a startup warning says so). | Nothing in the system uses Data Protection: no cookies, no antiforgery, no protected payloads; login tokens are signed with the shared `Jwt__SigningKey`. So the per-container key ring does not break statelessness. |

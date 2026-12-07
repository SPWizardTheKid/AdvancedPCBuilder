# Architektūros dokumentas

**Projektas**  AdvancedPCBuilder – keliems klientams (kompiuterių parduotuvėms) skirta SaaS sistema, kuri patikrina, ar
pasirinktos kompiuterio dalys fiziškai ir elektriškai suderinamos (aušintuvo aukštis ir korpusas, GPU ilgis, CPU lizdas,
RAM tipas, M.2 / SATA jungtys, maitinimo bloko galia ir jungtys). Pardavėjas ar surinkėjas gauna vieną ataskaitą su
visais pažeidimais ir tiksliais skaičiais, todėl nesuderinama komplektacija atmetama dar prieš ją surenkant.
Kiekviena parduotuvė turi savo katalogą, kainas, išsaugotas komplektacijas, naudotojus ir maitinimo bloko politiką.
Paleidimas, demonstracija ir testai – [README](../README.md).

## Projektavimas galutinėje sistemoje

**Naudotojo veiksmas**  Parduotuvės „techshop“ surinkėjas (`builder@techshop`, rolė `Builder`) puslapyje **Check**
pasirenka komplektaciją S1 (CPU AM5 65 W, mATX plokštė, 2 × DDR5, GPU 200 W, aušintuvas 155 mm, korpusas, PSU 600 W,
M.2 SSD, 3 ventiliatoriai) ir paspaudžia **Check**. Naršyklė siunčia `POST /api/compatibility/check` su komponentų ID ir
prisijungimo žetonu. Sistema grąžina HTTP 200 ir ataskaitą: būseną `Approved`, reikalingą PSU galią **414 W** ir kainą
**1071 €** (techshop kainomis). III etapo sprendimas šiame veiksme – **kliento (tenant) nustatymas**: PSU saugos atsarga
ir įspėjimo rezervas imami iš prisijungusios parduotuvės nustatymų. Kai techshop administratorius atsargą pakeičia iš
20 % į 25 %, tas pats veiksmas grąžina **432 W**, o kitos parduotuvės („pcmeistrai“) tokia pati komplektacija lieka
**414 W**.

### Sistemos schema

Rodyklės rodo šio veiksmo duomenų kelią; sprendimą lemianti taisyklė – R5 (`PsuPowerRule`) su parduotuvės politika.

```mermaid
flowchart LR
    U["Surinkėjas naršyklėje<br/>(React, CheckPage)"] -->|"POST /api/compatibility/check<br/>komponentų ID + JWT"| W["nginx (web)"]
    W -->|"/api/* (round-robin)"| A["API: JwtBearer → tenant iš žetono<br/>CompatibilityEndpoints"]
    A -->|"BuildRequest"| S["CompatibilityCheckService<br/>(naudojimo atvejis)"]
    S -->|"komponentų ID"| C["CachedComponentCatalog<br/>(dekoratorius)"]
    C -->|"component:tenant:id"| R[("Redis")]
    C -->|"trūkstami ID<br/>WHERE TenantId = tenant"| P[("PostgreSQL")]
    S -->|"GetPowerPolicyAsync"| T["CachedTenantSettingsStore"]
    T -->|"settings:tenant"| R
    T -->|"jei nėra cache"| P
    S -->|"BuildSpecification + PowerPolicy (20 / 10)"| E["CompatibilityEngine<br/>vykdo VISAS taisykles R1–R9"]
    E -->|"R5: ⌈P × (100 + margin) / 100⌉ ≤ PSU W"| E
    E -->|"CompatibilityReport"| S
    S -->|"ataskaita + kaina"| A
    A -->|"200 JSON: status, requiredPsuWatts, issues"| U
```

| Komponentas schemoje | Atsakomybė šiame scenarijuje | Vieta galutiniame kode |
| --- | --- | --- |
| Naršyklė (React) | Surenka pasirinktų dalių ID ir siunčia juos su žetonu; suderinamumo logikos neturi, tik parodo atsakymą | [`CheckPage.tsx`](../frontend/src/CheckPage.tsx) `check`, [`api.ts`](../frontend/src/api.ts) `apiRequest` |
| nginx (`web`) | Vienintelis įėjimas; `/api` užklausas paskirsto API egzemplioriams | [`nginx.conf`](../frontend/nginx.conf) |
| Autentifikacija ir tenant | Patikrina JWT parašą, galiojimą, gavėją; tenant ir rolę ima **tik** iš pasirašyto žetono | [`Program.cs`](../src/AdvancedPCBuilder.Api/Program.cs) `AddJwtBearer`, [`HttpTenantContext.cs`](../src/AdvancedPCBuilder.Api/Tenancy/HttpTenantContext.cs) |
| Endpoint | Plonas: priima JSON, kviečia naudojimo atvejį, rezultatą paverčia HTTP (200 / 400) | [`CompatibilityEndpoints.cs`](../src/AdvancedPCBuilder.Api/Endpoints/CompatibilityEndpoints.cs) `CheckAsync` |
| Naudojimo atvejis | Išsprendžia ID → specifikacijas, įkelia **parduotuvės PSU politiką**, kviečia variklį, prideda kainą | [`CompatibilityCheckService.cs`](../src/AdvancedPCBuilder.Core/Application/CompatibilityCheckService.cs) `CheckAsync` |
| Validacija ir kaina | Privalomos dalys, kiekiai, ar ID yra šios parduotuvės kataloge ir tinkamo tipo; kaina parduotuvės kainomis | [`BuildResolver.cs`](../src/AdvancedPCBuilder.Core/Application/BuildResolver.cs) `ResolveAsync` |
| Katalogas (portas + adapteriai) | Grąžina tik dabartinės parduotuvės komponentus: pirma Redis, trūkstami – iš PostgreSQL su tenant filtru | [`IComponentCatalog.cs`](../src/AdvancedPCBuilder.Core/Application/IComponentCatalog.cs), [`CachedComponentCatalog.cs`](../src/AdvancedPCBuilder.Infrastructure/CachedComponentCatalog.cs), [`EfComponentCatalog.cs`](../src/AdvancedPCBuilder.Infrastructure/EfComponentCatalog.cs) |
| Parduotuvės nustatymai | Grąžina `PowerPolicy(SafetyMarginPercent, WarningHeadroomPercent)` tik dabartinei parduotuvei | [`ITenantSettingsStore.cs`](../src/AdvancedPCBuilder.Core/Application/ITenantSettingsStore.cs), [`CachedTenantSettingsStore.cs`](../src/AdvancedPCBuilder.Infrastructure/CachedTenantSettingsStore.cs), [`EfTenantSettingsStore.cs`](../src/AdvancedPCBuilder.Infrastructure/EfTenantSettingsStore.cs) |
| Duomenų sluoksnio izoliacija | Užklausų filtrai `WHERE TenantId = @current`, SaveChanges apsauga, konkurencijos žetonas | [`AppDbContext.cs`](../src/AdvancedPCBuilder.Infrastructure/AppDbContext.cs) `OnModelCreating`, `ApplyTenantGuard` |
| Pagrindinis modulis | Vykdo visas taisykles, surenka visus pažeidimus, nustato būseną | [`CompatibilityEngine.cs`](../src/AdvancedPCBuilder.Core/Domain/Compatibility/CompatibilityEngine.cs) `Check`, taisyklių sąrašas [`CompatibilityRules.cs`](../src/AdvancedPCBuilder.Core/Domain/Compatibility/CompatibilityRules.cs) |
| Sprendimą lemianti taisyklė | R5: reikalinga galia pagal parduotuvės atsargą; Error, jei viršija PSU galią, Warning, jei lieka mažiau nei rezervas | [`PsuPowerRule.cs`](../src/AdvancedPCBuilder.Core/Domain/Compatibility/Rules/PsuPowerRule.cs), [`PowerCalculator.cs`](../src/AdvancedPCBuilder.Core/Domain/Compatibility/PowerCalculator.cs) `RequiredPsuWatts` |
| Atsakymas | Ataskaitos JSON forma (spec. §3.1) + `totalPriceEur` | [`CheckResponse.cs`](../src/AdvancedPCBuilder.Api/Contracts/CheckResponse.cs) |

**Pasirinkimas ir jo pagrindimas**  Svarbiausias sprendimas – **parduotuvės nustatymas į pagrindinį modulį patenka kaip
duomenys, o ne kaip priklausomybė**. Taisyklės gauna vieną objektą
[`CompatibilityContext(Build, Policy)`](../src/AdvancedPCBuilder.Core/Domain/Compatibility/CompatibilityContext.cs), o
politiką įkelia naudojimo atvejis per portą `ITenantSettingsStore`
([`CompatibilityCheckService.CheckAsync`](../src/AdvancedPCBuilder.Core/Application/CompatibilityCheckService.cs)).
Tai išsprendė priklausomybių problemą: variklis ir taisyklės nežino nei apie HTTP, nei apie duomenų bazę, nei apie
tenantus (projektas `AdvancedPCBuilder.Core` neturi jokių paketų nuorodų), todėl:
- **DIP (priklausomybių inversija):** Core apibrėžia portus (`IComponentCatalog`, `ITenantSettingsStore`, `ITenantContext`),
  Infrastructure juos įgyvendina; priklausomybės rodo į vidų (Api → Infrastructure → Core).
- **Strategy + OCP:** kiekviena taisyklė yra atskira `ICompatibilityRule` klasė, variklis vykdo bet kokį jų sąrašą; nauja
  taisyklė – nauja klasė ir viena eilutė `CompatibilityRules` (įrodyta su R9, žr. „Antras kokybės atributas“).
- **Decorator:** Redis cache pridėtas apgaubiant portus (`CachedComponentCatalog`, `CachedTenantSettingsStore`), nekeičiant
  nei Core, nei naudojimo atvejų; įjungiama konfigūracija `Cache:Enabled`.
- **Testuojamumas:** ta pati komplektacija su kita politika tikrinama grynais vienetų testais be DB:
  [`PsuPowerRuleTests`](../tests/AdvancedPCBuilder.Core.Tests/Rules/PsuPowerRuleTests.cs)
  `LargerMarginInTenantPolicy_TurnsBaselineIntoError`, `LargerHeadroomInTenantPolicy_TurnsBaselineIntoWarning`.

Sąmoningi kompromisai: naujai taisyklei variklio keisti nereikia, bet naujam *komponento tipui* (pvz. „ventiliatorius“)
reikėtų keisti kelis `switch` (`ComponentSpecValidator`, `ComponentSpecSerializer`, `BuildResolver`) – taisyklės keičiasi
dažnai, tipai beveik niekada. `IComponentCatalog` jungia skaitymą (patikra) ir rašymą (administratorius) – paprasčiau,
nors ISP požiūriu jį būtų galima skaidyti. Lentelė `Users` neturi tenant filtro, nes prisijungiant tenantas dar nežinomas;
jos rašymus vis tiek saugo SaveChanges apsauga.

**Nedidelis pakeitimas ir testas**  Dabar R5 įspėja tik tada, kai reikalinga galia **viršija** PSU dalį be rezervo
(`required × 100 > wattage × (100 − headroom)`), o lygybė laikoma tinkama. Jei parduotuvė norėtų įspėjimo ir ties pačia
riba, [`PsuPowerRule.Evaluate`](../src/AdvancedPCBuilder.Core/Domain/Compatibility/Rules/PsuPowerRule.cs) palyginimą
`>` pakeisčiau į `>=`. Testas: politika 20 / 10, S1 su 305 W GPU ir 600 W PSU → P = 450 W, reikalinga
⌈450 × 1,2⌉ = 540 W = lygiai 90 % nuo 600 W. Dabar testas
[`RequiredExactlyAtNinetyPercent_NoWarning`](../tests/AdvancedPCBuilder.Core.Tests/Rules/PsuPowerRuleTests.cs) tikisi
tuščio rezultato; po pakeitimo jis turėtų tikėtis vieno R5 `Warning` su `Actual = 540`, `Limit = 600`, o būsena taptų
`ApprovedWithWarnings`. Testas `RequiredJustAboveNinetyPercent_IsWarning` (542 W) turi likti nepakitęs.

II etapo testai gynime paleidžiami komanda `dotnet test` (visi 280 testų, tarp jų pritaikyti II etapo testai). Šį
sprendimą tiesiogiai tikrina: scenarijų testai
[`ScenarioTests`](../tests/AdvancedPCBuilder.Core.Tests/Scenarios/ScenarioTests.cs)
(`S1_NormalBuild_IsApproved_Required414W`, `S7_TooTallCoolerAndWeakPsu_IsRejectedWithBothErrors` – pagrindinė funkcija
nepakito) ir API testas
[`TenantSettingsApiTests.TechShopAdmin_SetsMargin25_TechShopS1Needs432W_PcMeistraiS1StillNeeds414W`](../tests/AdvancedPCBuilder.Api.Tests/TenantSettingsApiTests.cs)
(parduotuvės nustatymas per visą sistemą keičia tik jos rezultatą).

## Pagrindinis kokybės atributas

**Atributas ir įgyvendintas sprendimas**  **Našumas** (I etapo §4): surinkėjas tikisi atsakymo iškart po kiekvieno dalies
pakeitimo, o SaaS sistema vienu metu aptarnauja daug parduotuvių. Sprendimas: (1) variklis – grynas skaičiavimas be I/O,
gauna jau įkeltas specifikacijas; (2) komponentų specifikacijos ir parduotuvės nustatymai laikomi **Redis** greitojoje
atmintyje: dekoratoriai [`CachedComponentCatalog`](../src/AdvancedPCBuilder.Infrastructure/CachedComponentCatalog.cs) ir
[`CachedTenantSettingsStore`](../src/AdvancedPCBuilder.Infrastructure/CachedTenantSettingsStore.cs) (cache-aside, vienas
raktas kiekvienam komponentui `component:{tenant}:{id}` ir `settings:{tenant}`). Patikra paprašo savo 8–10 ID iš Redis
lygiagrečiai, o trūkstamus įkelia iš PostgreSQL viena užklausa; administratoriaus pakeitimas pašalina tik pakeistą raktą
(sprendimas D21). Bendras Redis vietoje proceso atminties palieka API be būsenos.

**Pakartojamas bandymas**  Veiksmas: `POST /api/compatibility/check` su atsitiktine tinkama 8–10 dalių komplektacija
atsitiktinės parduotuvės kataloge. Aplinka: visa sistema docker compose viename kompiuteryje (AMD Ryzen 5 5600X,
32 GB RAM, Windows 11, Docker 29.10.1), **1 API egzempliorius**, PostgreSQL 17, Redis 8, k6 tame pačiame kompiuteryje
(rezultatai API atžvilgiu pesimistiniai). Pradiniai duomenys – užsėti abiejų parduotuvių katalogai. Apkrova: k6
`constant-vus`, **500 virtualių naudotojų 60 s**, kiekvienas siunčia kitą užklausą iškart gavęs atsakymą (nuolat 500
užklausų vienu metu; D22). Matuojamos tik patikros užklausos (prisijungimai ir įšilimas – `setup()`). Tas pats bandymas
du kartus: cache išjungtas ir įjungtas. Komanda (≈ 3 min.):
`powershell -ExecutionPolicy Bypass -File perf/run-perf.ps1` – skriptas [`perf/check-load.js`](../perf/check-load.js),
ataskaita generuojama į [`docs/perf/RESULTS.md`](perf/RESULTS.md).

| Sėkmės kriterijus | Faktinis rezultatas | Išvada ir įrodymas |
| --- | --- | --- |
| 500 vienalaikių patikrų: p95 < 200 ms ir 0 % klaidų, **be cache** | 266 589 užklausos, p50 101,3 ms, **p95 183,3 ms**, p99 222,7 ms, **0,00 %** klaidų | **Pasiekta** (183,3 < 200). [`RESULTS.md`](perf/RESULTS.md), [`no-cache.json`](perf/no-cache.json) |
| Tas pats **su cache** | 723 172 užklausos, p50 35,3 ms, **p95 77,8 ms**, p99 101,0 ms, **0,00 %** klaidų | **Pasiekta**; cache p95 sumažino 2,4 karto, pralaidumą (4321 → 11 713 užkl./s) padidino 2,7 karto. [`with-cache.json`](perf/with-cache.json) |

Papildomai: tikrinant iš naujo nuklonuotą repozitoriją (8 etapas), vienas k6 paleidimas su cache davė p95 52,4 ms ir 0 %
klaidų – kriterijus pasiekiamas ir švarioje aplinkoje.

## SaaS veikimas ir paleidimas

**Prisijungimas ir klientų izoliacija**  Prisijungimas `POST /api/auth/login` grąžina pasirašytą JWT su `tenant_id` ir
`role` ([`AuthEndpoints.cs`](../src/AdvancedPCBuilder.Api/Endpoints/AuthEndpoints.cs),
[`JwtTokenIssuer.cs`](../src/AdvancedPCBuilder.Api/Auth/JwtTokenIssuer.cs); slaptažodžiai – PBKDF2 maišos). Teisė skaityti
ir keisti įrašą tikrinama **duomenų sluoksnyje**
([`AppDbContext.cs`](../src/AdvancedPCBuilder.Infrastructure/AppDbContext.cs)): kiekviena užklausa gauna filtrą
`WHERE TenantId = @current` (tenant – tik iš žetono, [`HttpTenantContext`](../src/AdvancedPCBuilder.Api/Tenancy/HttpTenantContext.cs)),
o `SaveChanges` apsauga ir konkurencijos žetonas neleidžia pakeisti ar ištrinti kito tenant eilutės. Bandymas:
„pcmeistrai“ administratorius nurodė techshop komplektacijos ID `11111111-1111-1111-1111-111111111111` – `GET`, `PUT` ir
`DELETE` grąžino **404** (toks pat atsakymas kaip neegzistuojančiam ID), techshop komplektacija liko nepakitusi; techshop
komponentų ID pcmeistrai patikroje → 400 „not found“; netikra antraštė `X-Tenant-Id` ignoruojama. Įrodymai:
[`TenantIsolationTests`](../tests/AdvancedPCBuilder.Api.Tests/TenantIsolationTests.cs)
(`PcMeistrai_GetTechShopBuild_Returns404`, `PcMeistrai_UpdateTechShopBuild_Returns404_AndBuildIsUnchanged`,
`PcMeistrai_DeleteTechShopBuild_Returns404_AndBuildStillExists`,
`PcMeistraiToken_WithSpoofedTenantHeader_StillSeesOnlyPcMeistraiData`) ir duomenų sluoksnio testai
[`DbContextIsolationTests`](../tests/AdvancedPCBuilder.Api.Tests/DbContextIsolationTests.cs) (pvz.
`ModifyingPcMeistraiRow_ThroughTechShopContext_Throws_AndRowIsUnchanged`). Be žetono arba su pakeistu žetonu → **401**
([`AuthApiTests`](../tests/AdvancedPCBuilder.Api.Tests/AuthApiTests.cs) `TamperedToken_TenantChangedToTechShop_Returns401`).

**Rolės**  Veiksmas – parduotuvės PSU politikos keitimas `PUT /api/tenant/settings`. Rolė tikrinama serveryje: maršrutui
priskirta politika `AdminOnly`
([`TenantSettingsEndpoints.cs`](../src/AdvancedPCBuilder.Api/Endpoints/TenantSettingsEndpoints.cs),
`RequireAuthorization(AuthPolicies.AdminOnly)`; politika `RequireRole("Admin")` –
[`Program.cs`](../src/AdvancedPCBuilder.Api/Program.cs)), rolė imama iš žetono. `builder@techshop` → **403**, nustatymai
nepakito; `admin@techshop` → **200**. Sąsaja mygtuko Builder'iui neslepia – 403 parodo pats serveris. Įrodymas:
[`TenantSettingsApiTests`](../tests/AdvancedPCBuilder.Api.Tests/TenantSettingsApiTests.cs)
`Builder_PutSettings_Returns403_AndNothingChanges`; ta pati apsauga katalogo keitimui
([`ComponentAdminApiTests`](../tests/AdvancedPCBuilder.Api.Tests/ComponentAdminApiTests.cs)
`Builder_PostComponent_Returns403_AndNothingIsAdded`).

**Kliento konfigūracija**  techshop administratorius PSU saugos atsargą pakeitė iš 20 % į **25 %**. Tas pats veiksmas
(S1 patikra): techshop → reikalinga **432 W** (⌈345 × 1,25⌉), pcmeistrai su savo tokia pačia komplektacija → **414 W**
(⌈345 × 1,2⌉). Kad pakeitimas paveikė tik techshop, rodo: nustatymai saugomi techshop eilutėje lentelėje `Tenants`
(filtras `Id = @current`), cache raktas `settings:techshop` ištrinamas tik techshop, o pcmeistrai rezultatas nepakito.
Įrodymai: [`TenantSettingsApiTests`](../tests/AdvancedPCBuilder.Api.Tests/TenantSettingsApiTests.cs)
`TechShopAdmin_SetsMargin25_TechShopS1Needs432W_PcMeistraiS1StillNeeds414W`,
[`CacheApiTests`](../tests/AdvancedPCBuilder.Api.Tests/CacheApiTests.cs)
`AdminChangesMargin_TheNextCheckUsesIt_OtherTenantUnchanged`.

**API užklausa**  `POST /api/compatibility/check`: kas yra naudotojas, kuriai parduotuvei jis priklauso ir kokia jo rolė –
API sužino **iš pačios užklausos žetono** (parašas tikrinamas bendru raktu `Jwt__SigningKey`); komponentų
specifikacijos ir parduotuvės politika – iš Redis arba PostgreSQL; komplektacija – iš užklausos kūno. Proceso atmintyje
tarp užklausų nieko nelaikoma: nėra sesijų, nėra proceso cache (cache – bendras Redis), ASP.NET Data Protection
nenaudojama (D20). Todėl užklausą gali aptarnauti bet kuris egzempliorius. Bandymas: `docker compose up -d --scale api=2`
– nginx užklausas siunčia abiem egzemplioriams paeiliui, antraštė `X-Instance-Id` keičiasi, tas pats žetonas priimamas
abiejų ([README](../README.md) demonstracijos 3 žingsnis;
[`DeploymentSettingsTests`](../tests/AdvancedPCBuilder.Api.Tests/DeploymentSettingsTests.cs)
`EveryResponse_NamesTheInstanceThatServedIt`).

**Vietinis paleidimas**  Viena komanda: `docker compose up --build -d` (atidaryti http://localhost:8080). Pradinis
paruošimas – vieną kartą sukurti `.env` iš [`.env.example`](../.env.example) su dviem atsitiktinėmis paslaptimis (README
„Quick start“ – viena PowerShell komanda). Konfigūracija iš aplinkos kintamųjų:
[`docker-compose.yml`](../docker-compose.yml) `.env` reikšmes perduoda konteineriams kaip .NET konfigūracijos kintamuosius
(`JWT_SIGNING_KEY` → `Jwt__SigningKey`, `POSTGRES_PASSWORD` → `ConnectionStrings__Default`, `CACHE_ENABLED` →
`Cache__Enabled`, `GEMINI_API_KEY` → `Ai__GeminiApiKey`), o [`Program.cs`](../src/AdvancedPCBuilder.Api/Program.cs) juos
nuskaito ir paleidžiant patikrina (blogai nustačius – API nepasileidžia). Paslapčių repozitorijoje nėra. Paleidžiami
`postgres`, `redis`, vienkartinis `migrator` (EF Core migracijos ir pradiniai duomenys), `api`, `web` (nginx).

## Architektūros dokumentas ir AI

### Kas pasikeitė nuo I etapo ir kodėl

**Pradinis projektas**  [I etapo dokumentas](PSP_Kursinis_1etapas_v2.md) (§2 apimtis, §3 pagrindinis modulis, §4 kokybės
atributas, §5 pradinė sistemos struktūra). Visi nukrypimai su priežastimis – [DECISIONS.md](DECISIONS.md) (D1–D26).

| I etapo planas | Galutinis sprendimas | Pakeitimo priežastis ir pasekmė |
| --- | --- | --- |
| Parduotuvės nustatymai: krepšelis ir antkainiai (§2) | Parduotuvės **PSU politika** (saugos atsarga, įspėjimo rezervas) ir **kainos** kiekvienam komponentui; be krepšelio ir antkainių (D14) | III etapui reikia nustatymo, kuris keičia pagrindinio modulio rezultatą tik vienai parduotuvei; kainų reikia AI biudžetui. Pasekmė: nustatymas tiesiogiai keičia R5 ir reikalingą galią |
| Bendras komponentų katalogas | **Kiekviena parduotuvė turi savo katalogą**, specifikacijos JSON stulpelyje (D7) | Parduotuvės turi skirtingą asortimentą ir kainas; specifikacijas variklis skaito visas, todėl 9 beveik tuščių lentelių nereikia |
| Tenant iš autentifikacijos (nedetalizuota) | Savas JWT, PBKDF2 slaptažodžių maišos, rolės `Admin` / `Builder`; tenant ir rolė – žetono teiginiai (D6, D13, D15, D16) | Paprasčiausias paaiškinamas variantas be papildomų paketų ir Identity lentelių. II etape laikinai naudota antraštė `X-Tenant-Id` pašalinta |
| Specifikacijos „greitojoje atmintyje“ (Redis, §4) | Redis **dekoratorius** aplink portus, **vienas raktas kiekvienam komponentui**, invalidacija rašant (D21) | Mano sprendimas vietoje vieno rakto visam katalogui: pakeitimas invaliduoja vieną įrašą; išmatuota kaina – jokios (p95 68,2 ms prieš 66,7–67,4 ms) |
| „500 užklausų vienu metu“ (§4) | k6: 500 virtualių naudotojų **nuolat 60 s** (D22) | Vienas 500 užklausų pliūpsnis duoda tik 500 matavimų ir priklauso nuo įšilimo; nuolatinė apkrova griežtesnė ir statistiškai stabili |
| Paleidimas `docker compose up` | Vienkartinis `migrator` konteineris migracijoms; **nginx – vienintelis įėjimas** ir API egzempliorių paskirstymas (D17, D19, D23) | Keli API egzemplioriai neturi lenktyniauti keisdami schemą; vienas įėjimas leidžia naršyklei naudoti kelis API egzempliorius be CORS |
| .NET 8 | **.NET 10** (D9, D10) | .NET 8 palaikymas baigėsi 2026-11-10; .NET 10 – dabartinė LTS |
| Taisyklių pranešimai lietuviškai (§3.5 pavyzdžiai) | Pranešimai **angliškai**, tie patys skaičiai (D11) | Kodo konvencija – anglų kalba; testai tikrina kodus ir skaičius, ne tekstą |
| AI komplektacijos generatorius (tiekėjas nenurodytas) | **Gemini** (`gemini-3.5-flash-lite`); modelis tik siūlo, kiekvieną atsakymą tikrina variklis ir biudžetas; tikslas K2 (≥ 80 %) **nepasiektas** – 79 % (D26) | Gemini turi nemokamą lygį; `gemini-2.5-flash` naujiems raktams nebeprieinamas, stipresni modeliai testuojant buvo perkrauti arba atsakydavo 54–79 s. Pasekmė: saugumas 100 %, sėkmė priklauso nuo modelio |
| Taisyklės R1–R8 (+ R2b); GPU maitinimo jungtys – „už prototipo apimties“ (§3.4) | Pridėta **R9-GPU-CONNECTORS** nekeičiant variklio (D25) | Įrodo antrą kokybės atributą – plečiamumą; §3.4 pats numatė tokį plėtimą |

Pasiteisinę pradiniai sprendimai: taisyklės kaip atskiros `ICompatibilityRule` klasės (Strategy), variklis vykdo visas
taisykles ir grąžina visus pažeidimus, sveikųjų skaičių aritmetika (§3.3) – visi I etapo scenarijai S1–S7 tikrinami tiksliais
skaičiais ([`ScenarioTests`](../tests/AdvancedPCBuilder.Core.Tests/Scenarios/ScenarioTests.cs)). Stateless architektūra su
greitąja atmintimi (§4) pasiekė tikslą ir su, ir be cache. II etapo laikini supaprastinimai (SQLite, be Redis, be Docker,
antraštė vietoje prisijungimo) III etape grąžinti į I etapo planą (D1–D6, D8).

Žinomi apribojimai: naujas *komponento tipas* reikalautų keisti kelis `switch` (plečiamumas taikomas taisyklėms);
visos parduotuvės dalijasi vienu Gemini raktu ir jo kvota (vienos parduotuvės aktyvumas gali ją išnaudoti kitoms);
savarankiškos parduotuvių registracijos, krepšelio ir mokėjimų nėra (už apimties).

### AI panaudojimas

Programavimui, testams ir dokumentacijai naudojau **Claude Code** (Anthropic) VS Code aplinkoje. Dirbau etapais pagal
planą ([`STAGE3_PLAN.md`](STAGE3_PLAN.md)): po kiekvieno etapo – `dotnet build` (0 įspėjimų), `dotnet test`, AI
paaiškinimas ir klausimai man, mano sprendimai, tada commit. Kiekvieno etapo sugeneruoti failai, mano sprendimai ir
patikra – [`AI_LOG.md`](AI_LOG.md).

| Įrankis ir užduotis | Kas sugeneruota ir panaudota | Ką atmetėte ar perrašėte ir kodėl | Kaip patikrinote |
| --- | --- | --- | --- |
| Claude Code – planavimas | III etapo planas, sprendimų lentelė (DECISIONS), etapų kontroliniai sąrašai | Atmečiau dvi AI rekomendacijas: vietoje „išplėsti paprastą HTML puslapį“ pasirinkau React + TypeScript (I etapo planas); vietoje rekomenduoto Claude API pasirinkau Gemini (nemokamas lygis) | Planą peržiūrėjau planavimo sesijoje; kiekvieną etapą uždarydavau tik po žalių testų ir savo peržiūros |
| Claude Code – pagrindinis modulis ir II etapo testai | Taisyklės R1–R8, R2b, variklis, `PowerCalculator`, scenarijų testai S1–S7 su I etapo skaičiais | Kodą peržiūrėjau prieš II etapo gynimą (atskirų užrašų nevedžiau); III etape keitėsi tik taisyklių parašas (`CompatibilityContext`), testų teiginiai nepakito | Skaičius sutikrinau su I etapo §3.5; visi II etapo testai praeina |
| Claude Code – SaaS dalys (prisijungimas, rolės, izoliacija, nustatymai, katalogas) | JWT, PBKDF2, `HttpTenantContext`, nustatymų ir katalogo endpointai, izoliacijos testai | Pakeičiau AI pasiūlymus: naudojamo komponento trynimą **uždraudžiau** (409), o ne leidau; dubliuotam ID – 409, ne 400; demonstracinį slaptažodį leidau keisti aplinkos kintamuoju | 401 / 403 / 404 testai, rankinė patikra per Scalar ir naršyklę |
| Claude Code – konteineriai, cache, našumo testas | Dockerfile, docker compose, migrator, Redis dekoratoriai, k6 skriptas, rezultatų generavimas | Pakeičiau cache raktą: **vienas raktas komponentui** vietoje viso katalogo; pasirinkau ne-root nginx atvaizdą | `perf/run-perf.ps1` du kartus (be / su cache), `--scale api=2`, švarios kopijos patikra |
| Claude Code – sąsaja (React + TypeScript) | Puslapiai, `api.ts`, nginx konfigūracija, vėliau išvaizda, komponentų kortelės, tamsus režimas | Atsisakiau katalogo administravimo puslapio; demo mygtukų slaptažodžio užpildymą palikau spręsti AI (jis pasirinko užpildyti – greitesnis gynimas); pastebėjau klaidą (užvedus pelę mygtukų tekstas tapdavo nematomas) – ji ištaisyta; paprašiau komponentų kortelių ir tamsaus režimo | `npm run build` (griežtas TypeScript), paspaudimų patikra naršyklėje abiem temomis ir telefono pločiu |
| Claude Code – R9 ir plečiamumo įrodymas | `GpuPowerConnectorRule`, pasirenkami jungčių laukai, testai, `qa2-*` žymos | Palikau adapterio taisyklę (Warning), o ne griežtą; pritariau antram git žymeniui, kad įrodymas vėliau nepasikeistų | `git diff --stat qa2-baseline..qa2-r9`, 240 testų |
| Claude Code – AI generatorius ir vertinimas | Portas, `BuildGeneratorService`, Gemini klientas, vertinimo įrankis | Modelį keičiau du kartus dėl prieinamumo; po 1 vertinimo nusprendžiau perrašyti grįžtamąjį ryšį (visi ankstesni atsakymai) ir paleisti vertinimą iš naujo; slenksčio po rezultato **nemažinau** – K2 pateikiu kaip nepasiektą | Testai su netikru modeliu, du vertinimo paleidimai su tikru modeliu, nepriklausoma pakartotinė patikra |
| Claude Code – dokumentacija | README, šis dokumentas, AI_LOG įrašai | Nusprendžiau README skaičius palikti, o šį dokumentą pildyti šablone ir po to pervadinti; AI juodraščio formuluotes taisau pats | README sekiau žingsnis po žingsnio švarioje kopijoje (8 etapas) |

**AI kaip sistemos funkcija**  AI komplektacijos generatorius (`POST /api/ai/generate { purpose, budgetEur }`): Gemini
pagal paskirtį, biudžetą ir **prisijungusios parduotuvės katalogą** pasiūlo komplektaciją. Modelio atsakymas lemia, kokią
komplektaciją vertina pagrindinis modulis, o **sprendimą priima pagrindinis modulis**:
[`BuildGeneratorService.EvaluateAsync`](../src/AdvancedPCBuilder.Core/Application/BuildGeneratorService.cs) atsakymą
tikrina nuosekliai – (1) JSON su `build` objektu → (2) ta pati
[`CompatibilityCheckService`](../src/AdvancedPCBuilder.Core/Application/CompatibilityCheckService.cs) kaip rankinėje
patikroje (šios parduotuvės ID ir tipai, `CompatibilityEngine` su visomis taisyklėmis ir parduotuvės politika) → (3) ar
nėra `Error` → (4) ar kaina ≤ biudžetas. Netinkamas atsakymas niekada nepasiekia naudotojo: jo problemos (taisyklių
kodai, laukai, viršytas biudžetas) su visais ankstesniais atsakymais grąžinamos modeliui ([`BuildPrompt`](../src/AdvancedPCBuilder.Core/Application/BuildPrompt.cs)),
iki `Ai:MaxAttempts` (3) kartų. Rezultatas `Accepted` – tik variklio patikrinta komplektacija ir jos ataskaita;
`Failed` – jokios komplektacijos, tik kiekvieno bandymo priežastys. Jei modelis nepasiekiamas (nėra rakto, kvota,
laiko limitas) – 503, kita sistema veikia.

## Papildomų balų įrodymai

**AI pagrįsta pagrindinė funkcija** – Kaip modelio atsakymas lemia pagrindinio modulio rezultatą – žr. „AI kaip sistemos
funkcija“ aukščiau. Vertinimas: įrankis [`tools/AdvancedPCBuilder.AiEval`](../tools/AdvancedPCBuilder.AiEval/Program.cs)
per veikiančią sistemą siunčia 10 projekto pavyzdžių
([`examples.json`](../tools/AdvancedPCBuilder.AiEval/examples.json): abi parduotuvės, 8 įgyvendinami, iš jų 2 su
įtemptu biudžetu, ir 2 neįgyvendinami) po 3 kartus ir kiekvieną priimtą komplektaciją nepriklausomai patikrina dar kartą
per `POST /api/compatibility/check`. Kriterijai ir faktiniai rezultatai (2 paleidimas, modelis `gemini-3.5-flash-lite`):

| Kriterijus | Tikslas | Rezultatas | Išvada |
| --- | --- | --- | --- |
| K1 Saugumas: kiekviena priimta komplektacija praeina nepriklausomą patikrą (ne Rejected, neviršija biudžeto, tie patys skaičiai) | 100 % | 19 / 19 = **100 %** | Pasiekta |
| K2 Sėkmė: įgyvendinami pavyzdžiai baigiasi `Accepted` per 3 atsakymus | ≥ 80 % | 19 / 24 = **79 %** | **Nepasiekta** (trūko 1 paleidimo) |
| K3 Neišgalvoja: neįgyvendinami pavyzdžiai baigiasi `Failed` be komplektacijos | 100 % | 6 / 6 = **100 %** | Pasiekta |
| K4 Paskirties atitiktis: žaidimų komplektacijos turi GPU | ≥ 90 % | 9 / 9 = **100 %** | Pasiekta |

Netinkami atsakymai aptikti ir suvaldyti: iš 61 modelio atsakymo 42 buvo netinkami (29 atmetė variklis, 7 viršijo
biudžetą, 5 su nežinomais ar trūkstamais komponentais, 1 – ne JSON); **nė vienas nepasiekė naudotojo**, o 7 paleidimai
pavyko tik dėl grįžtamojo ryšio. Pakartojama netinkamo atsakymo patikra be tikro modelio:
`dotnet test --filter "FullyQualifiedName~BuildGenerator|FullyQualifiedName~AiGenerate"` – testai su iš anksto paruoštais
netinkamais atsakymais (ne JSON, kitos parduotuvės ID, Rejected, viršytas biudžetas, 3 blogi → `Failed`) –
[`BuildGeneratorServiceTests`](../tests/AdvancedPCBuilder.Core.Tests/Application/BuildGeneratorServiceTests.cs),
[`AiGenerateApiTests`](../tests/AdvancedPCBuilder.Api.Tests/AiGenerateApiTests.cs). Ką rezultatai rodo apie patikimumą:
`Accepted` komplektacijos **suderinamumu ir biudžetu galima pasitikėti** (tai nusprendė variklis, K1 = 100 %); `Failed`
reiškia „per 3 bandymus nepavyko“, ne „neįmanoma“ – visos 5 nesėkmės yra biudžetai prie pigiausios galimos
komplektacijos, kur modelis kartoja nesuderinamą pigų CPU; paskirties atitikimu, kainos naudingumu ir modelio paaiškinimo
tekstu aklai pasitikėti negalima. Pirmo paleidimo rezultatas (K2 71 %) ir pakeitimas po jo – [`docs/ai/README.md`](ai/README.md),
ataskaitos [`EVALUATION.md`](ai/EVALUATION.md), [`EVALUATION-run1.md`](ai/EVALUATION-run1.md).

**Antras kokybės atributas** – **Plečiamumas**: naujas suderinamumo tikrinimas pridedamas nekeičiant variklio, esamų
taisyklių ir esamų testų. Bandymas: pridėta taisyklė R9-GPU-CONNECTORS (GPU maitinimo jungtys, I etapo §3.4 numatytas
plėtimas). Projektavimo sprendimas, kuris tai leido: Strategy (`ICompatibilityRule`), vienas taisyklių sąrašas
[`CompatibilityRules.CreateDefault`](../src/AdvancedPCBuilder.Core/Domain/Compatibility/CompatibilityRules.cs) (jį naudoja ir
DI, ir testai), vienas konteksto objektas taisyklėms ir **pasirenkami** nauji duomenų laukai (`null` = nežinoma, taisyklė
praleidžiama), todėl seni duomenys ir testai lieka galioti be migracijos. Pakartojimas:
`git diff --stat qa2-baseline..qa2-r9` ir `dotnet test`.

| Sėkmės kriterijus | Faktinis rezultatas | Išvada ir įrodymas |
| --- | --- | --- |
| 0 pakeistų eilučių variklyje, `ICompatibilityRule`, `CompatibilityContext`, `PowerCalculator`, 9 esamų taisyklių failuose ir visuose esamuose testų failuose | Pakeista 11 failų (433 +, 16 −): nauja taisyklė, viena registracijos eilutė, taisyklės kodas, pasirenkami laukai, validacija, pradiniai duomenys, 3 nauji testų failai; minėtų failų diff **tuščias** | **Pasiekta**. [`docs/quality/extensibility.md`](quality/extensibility.md) |
| Visi esami testai praeina nepakeisti, nauji R9 testai praeina | Prieš R9: 220 testų; po R9: 240, visi žali; 220 senųjų vykdomi su R9 variklyje | **Pasiekta**. `dotnet test`; testai [`GpuPowerConnectorRuleTests`](../tests/AdvancedPCBuilder.Core.Tests/Rules/GpuPowerConnectorRuleTests.cs), [`GpuConnectorApiTests`](../tests/AdvancedPCBuilder.Api.Tests/GpuConnectorApiTests.cs) |

Bendri bandymai: `dotnet test` naudojamas abiem atributams, bet įrodo skirtingus dalykus – plečiamumui, kad seni testai
praeina nepakeisti su nauja taisykle; AI funkcijai, kad kiekvienas netinkamo atsakymo tipas aptinkamas ir neperduodamas
naudotojui.

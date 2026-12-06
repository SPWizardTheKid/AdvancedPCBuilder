# Performance test of the main quality attribute (spec section 4), reproducible with one command from the repository root:
#   powershell -ExecutionPolicy Bypass -File perf/run-perf.ps1
# Needs Docker Desktop running and .env (README). Takes about 3 minutes. It runs perf/check-load.js (k6 in Docker)
# twice against the full docker compose system: first with the Redis cache OFF, then ON, and writes
#   docs/perf/no-cache.json, docs/perf/with-cache.json   k6 summaries (login tokens removed)
#   docs/perf/RESULTS.md                                 conditions, p50/p90/p95/p99, errors, verdict (generated)
# At the end the API runs with the cache on again (the normal setting).
# Works in Windows PowerShell 5.1 and PowerShell 7.
param(
    [int]$Vus = 500,
    [string]$Duration = '60s'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot
$invariant = [Globalization.CultureInfo]::InvariantCulture
$utf8NoBom = New-Object Text.UTF8Encoding $false

function Assert-ExitCode([string]$step) {
    if ($LASTEXITCODE -ne 0) { throw "$step failed (exit code $LASTEXITCODE)." }
}

# One run: start/re-create the API with the given cache setting, then let k6 load it.
function Invoke-LoadTest([string]$cacheEnabled, [string]$resultName) {
    Write-Host ""
    Write-Host "==== Cache enabled: $cacheEnabled -> docs/perf/$resultName.json ====" -ForegroundColor Cyan

    # docker compose reads CACHE_ENABLED from the environment (it wins over .env) and re-creates the API with it.
    $env:CACHE_ENABLED = $cacheEnabled
    docker compose up --build -d --wait
    Assert-ExitCode 'docker compose up'

    # Start each run with an empty cache, so the cache-on run also includes its misses (first reads).
    docker compose exec -T redis redis-cli FLUSHALL | Out-Null
    Assert-ExitCode 'Flushing Redis'

    docker compose --profile perf run --rm -e "VUS=$Vus" -e "DURATION=$Duration" k6 `
        run --summary-export "/results/$resultName.json" /perf/check-load.js
    # Exit code 99 = the run finished but a threshold failed: still a result to report. Anything else is an error.
    if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne 99) { throw "k6 failed (exit code $LASTEXITCODE)." }

    # setup() returns the login tokens to the virtual users and k6 exports them; never commit them.
    $path = Join-Path $repoRoot "docs/perf/$resultName.json"
    $summary = Get-Content $path -Raw | ConvertFrom-Json
    $summary.PSObject.Properties.Remove('setup_data')
    [IO.File]::WriteAllText($path, ($summary | ConvertTo-Json -Depth 20), $utf8NoBom)
    return $summary
}

function Format-Ms($value) { return $value.ToString('0.0', $invariant) }

# One table row from a k6 summary; the verdict is computed here from the numbers (spec section 4 criterion).
function Get-ResultRow([string]$label, $summary) {
    $duration = $summary.metrics.'http_req_duration{name:check}'
    $failed = $summary.metrics.'http_req_failed{name:check}'
    $requests = $failed.passes + $failed.fails   # "passes" of http_req_failed = requests that FAILED
    $failedPercent = 100.0 * $failed.passes / $requests
    $passed = ($duration.'p(95)' -lt 200) -and ($failed.passes -eq 0) -and ($summary.metrics.checks.fails -eq 0)
    $verdict = if ($passed) { '**PASS**' } else { '**FAIL**' }
    return '| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} | {8} | {9} % | {10} |' -f $label,
        $requests, $summary.metrics.iterations.rate.ToString('0', $invariant), (Format-Ms $duration.avg), (Format-Ms $duration.med),
        (Format-Ms $duration.'p(90)'), (Format-Ms $duration.'p(95)'), (Format-Ms $duration.'p(99)'),
        (Format-Ms $duration.max), $failedPercent.ToString('0.00', $invariant), $verdict
}

try {
    $noCache = Invoke-LoadTest 'false' 'no-cache'
    $withCache = Invoke-LoadTest 'true' 'with-cache'
}
finally {
    # Back to the normal setting (cache on, as in .env / docker-compose.yml).
    Remove-Item Env:CACHE_ENABLED -ErrorAction SilentlyContinue
    docker compose up -d --wait | Out-Null
}

# ---- Conditions of the run, for docs/perf/RESULTS.md ----
$cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim()
$computer = Get-CimInstance Win32_ComputerSystem
$hostRamGb = [math]::Round($computer.TotalPhysicalMemory / 1GB)
$os = (Get-CimInstance Win32_OperatingSystem).Caption
$dockerInfo = (docker info --format '{{.ServerVersion}}|{{.NCPU}}|{{.MemTotal}}') -split '\|'
$dockerRamGb = [math]::Round([double]$dockerInfo[2] / 1GB, 1).ToString($invariant)
$k6Version = (docker compose --profile perf run --rm k6 version) -join ' '
$commit = (git rev-parse --short HEAD)
# docs/perf/ is written by this script itself, so it does not count as an uncommitted change of the tested code.
if (git status --porcelain -- . ':!docs/perf') { $commit = "$commit + uncommitted changes" }

$noCacheP95 = $noCache.metrics.'http_req_duration{name:check}'.'p(95)'
$withCacheP95 = $withCache.metrics.'http_req_duration{name:check}'.'p(95)'
$noCacheRate = $noCache.metrics.iterations.rate   # one iteration = one check
$withCacheRate = $withCache.metrics.iterations.rate

$report = @"
# Performance test results - main quality attribute (spec section 4)

Generated by ``perf/run-perf.ps1`` on $((Get-Date).ToString('yyyy-MM-dd HH:mm', $invariant)) (do not edit by hand: run the script again).
Raw k6 summaries: [no-cache.json](no-cache.json), [with-cache.json](with-cache.json).

## Scenario (``perf/check-load.js``)

- **Load:** $Vus virtual users (k6 ``constant-vus``) for $Duration; each sends its next request as soon as the previous
  answer arrives, so $Vus compatibility checks are in progress at every moment.
- **Request:** ``POST /api/compatibility/check`` with a Builder token of a random tenant (techshop / pcmeistrai) and a
  random **valid** build of 8-10 components from that tenant's catalog (CPU, motherboard, GPU, cooler, case, PSU,
  1-2 RAM modules, 1-2 drives, 0-4 case fans). Results are Approved, ApprovedWithWarnings or Rejected - all HTTP 200.
- **Measured:** only these check requests. Before the load, ``setup()`` logs in one Builder per tenant, reads both
  catalogs and sends 50 warm-up checks per tenant (JIT compilation, connection pools); none of this is measured.
- **Each response is verified:** HTTP 200 and a report status in the body (k6 ``checks``).
- **Criterion (spec section 4):** p95 < 200 ms **and** 0 % failed requests (HTTP errors or timeouts).
- **Cache off vs on:** the same system and data; only ``Cache__Enabled`` differs. Off: each check reads the tenant's
  components and PSU settings from PostgreSQL. On: from Redis (cache-aside; the cache is emptied before the run, so
  first reads are misses).

## Conditions

| | |
|---|---|
| Machine | $cpu, $($computer.NumberOfLogicalProcessors) logical processors, $hostRamGb GB RAM, $os |
| Docker | Engine $($dockerInfo[0]); available to containers: $($dockerInfo[1]) CPUs, $dockerRamGb GB |
| Topology | Everything on this one machine in docker compose: k6, **1 API instance**, PostgreSQL 17, Redis 8. k6 uses the same CPUs as the API, so the numbers are pessimistic for the API. |
| k6 | $k6Version (Docker image ``grafana/k6``) |
| Code | commit $commit |

## Results (check requests only, times in ms)

| Cache | Requests | Req/s | avg | p50 | p90 | p95 | p99 | max | Failed | Verdict |
|---|---|---|---|---|---|---|---|---|---|---|
$(Get-ResultRow 'off' $noCache)
$(Get-ResultRow 'on' $withCache)

**Effect of the cache:** p95 $(Format-Ms $noCacheP95) ms -> $(Format-Ms $withCacheP95) ms
($(($noCacheP95 / $withCacheP95).ToString('0.0', $invariant))x lower); throughput $($noCacheRate.ToString('0', $invariant)) -> $($withCacheRate.ToString('0', $invariant)) requests/s
($(($withCacheRate / $noCacheRate).ToString('0.0', $invariant))x). With the cache a check needs no database query: the engine works on specs held in memory (Redis), as planned in spec section 4.
"@

[IO.File]::WriteAllText((Join-Path $repoRoot 'docs/perf/RESULTS.md'), $report, $utf8NoBom)
Write-Host ""
Write-Host "Done: docs/perf/RESULTS.md" -ForegroundColor Green
Get-Content (Join-Path $repoRoot 'docs/perf/RESULTS.md') | Select-Object -Skip 34 -First 6

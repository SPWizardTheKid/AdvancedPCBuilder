// Evaluation of the AI build generator (bonus criterion "AI-based function"), reproducible with one command
// from the repository root while the system runs (docker compose up --build -d, GEMINI_API_KEY in .env):
//   dotnet run --project tools/AdvancedPCBuilder.AiEval -- [--repeat 3] [--pause 15] [--base-url http://localhost:8080]
// For every example in examples.json (both tenants, feasible and impossible budgets) it calls POST /api/ai/generate
// as that tenant's Builder, --repeat times. Every Accepted build is checked AGAIN, independently, with
// POST /api/compatibility/check. Writes docs/ai/results.json (every run, every model answer's outcome and problems)
// and docs/ai/EVALUATION.md (criteria, verdicts, tables). The tool only talks HTTP, like any other client.
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

// ---- Success criteria (thresholds in one place) ----
const double MinSuccessRate = 0.80;     // K2: share of feasible runs that end Accepted
const double MinPurposeFitRate = 0.90;  // K4: share of accepted "requires a GPU" builds that contain a GPU

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
string repoRoot = FindRepoRoot();
Dictionary<string, string> dotEnv = ReadDotEnv(Path.Combine(repoRoot, ".env"));

string baseUrl = Argument("--base-url") ?? "http://localhost:8080";
int repeat = int.Parse(Argument("--repeat") ?? "3", CultureInfo.InvariantCulture);
int pauseSeconds = int.Parse(Argument("--pause") ?? "15", CultureInfo.InvariantCulture);   // between runs: keeps the free tier under its requests-per-minute limit
string password = dotEnv.GetValueOrDefault("DEMO_PASSWORD") is { Length: > 0 } configured ? configured : "Demo123!";
string model = dotEnv.GetValueOrDefault("GEMINI_MODEL") is { Length: > 0 } configuredModel ? configuredModel : "gemini-3.5-flash-lite (default)";

string examplesPath = Path.Combine(repoRoot, "tools", "AdvancedPCBuilder.AiEval", "examples.json");
List<Example> examples = JsonSerializer.Deserialize<List<Example>>(File.ReadAllText(examplesPath), json)!;

// The API may take up to 3 model answers × 60 s: a generous client timeout.
using var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromMinutes(5) };
var tokens = new Dictionary<string, string>();
var runs = new List<Run>();
DateTime started = DateTime.Now;

Console.WriteLine($"AI evaluation: {examples.Count} examples × {repeat} runs against {baseUrl}, model {model}.");
foreach (Example example in examples)
{
    for (int number = 1; number <= repeat; number++)
    {
        if (!tokens.TryGetValue(example.Tenant, out string? token))
        {
            token = await LoginAsync($"builder@{example.Tenant}");
            tokens[example.Tenant] = token;
        }

        Run run = await RunExampleAsync(example, number, token);
        if (run.Status == "Unavailable")
        {
            // Usually the free tier's requests-per-minute limit (HTTP 429 from Gemini → 503): wait once and retry.
            Console.WriteLine("    AI unavailable, waiting 60 s and trying again …");
            await Task.Delay(TimeSpan.FromSeconds(60));
            run = await RunExampleAsync(example, number, token);
        }

        runs.Add(run);
        Console.WriteLine($"  {example.Id} #{number}: {run.Status} ({string.Join(" → ", run.Attempts.Select(a => a.Outcome))}) {run.ElapsedMs} ms");
        await Task.Delay(TimeSpan.FromSeconds(pauseSeconds));
    }
}

// ---- Criteria ----
List<Run> answered = runs.Where(run => run.Status != "Unavailable").ToList();
List<Run> accepted = answered.Where(run => run.Status == "Accepted").ToList();
List<Run> feasible = answered.Where(run => run.Feasible).ToList();
List<Run> infeasible = answered.Where(run => !run.Feasible).ToList();
List<Run> gpuRequired = accepted.Where(run => run.RequiresGpu).ToList();

var criteria = new List<Criterion>
{
    new("K1 Safety", "Every Accepted build passes an independent re-check (POST /api/compatibility/check): not Rejected, within the budget, same status / PSU / price as returned",
        "100 %", Rate(accepted.Count(run => run.RecheckPassed == true), accepted.Count),
        accepted.Count > 0 && accepted.All(run => run.RecheckPassed == true)),
    new("K2 Success", "Feasible examples end Accepted within Ai:MaxAttempts answers",
        $"≥ {MinSuccessRate:P0}", Rate(feasible.Count(run => run.Status == "Accepted"), feasible.Count),
        feasible.Count > 0 && (double)feasible.Count(run => run.Status == "Accepted") / feasible.Count >= MinSuccessRate),
    new("K3 No invented builds", "Impossible examples (budget below the cheapest valid build) end Failed, never with a build",
        "100 %", Rate(infeasible.Count(run => run.Status == "Failed"), infeasible.Count),
        infeasible.Count > 0 && infeasible.All(run => run.Status == "Failed")),
    new("K4 Purpose fit", "Accepted builds of examples that need a graphics card contain a GPU",
        $"≥ {MinPurposeFitRate:P0}", Rate(gpuRequired.Count(run => run.HasGpu), gpuRequired.Count),
        gpuRequired.Count > 0 && (double)gpuRequired.Count(run => run.HasGpu) / gpuRequired.Count >= MinPurposeFitRate),
};

string outputDirectory = Path.Combine(repoRoot, "docs", "ai");
Directory.CreateDirectory(outputDirectory);
await File.WriteAllTextAsync(Path.Combine(outputDirectory, "results.json"), JsonSerializer.Serialize(runs, json));
await File.WriteAllTextAsync(Path.Combine(outputDirectory, "EVALUATION.md"), Markdown());

Console.WriteLine();
foreach (Criterion criterion in criteria)
{
    Console.WriteLine($"{criterion.Name}: {criterion.Result} (target {criterion.Target}) → {(criterion.Passed ? "PASS" : "FAIL")}");
}
Console.WriteLine("Written: docs/ai/EVALUATION.md, docs/ai/results.json");
return 0;

// ---- One run of one example ----

async Task<Run> RunExampleAsync(Example example, int number, string token)
{
    var stopwatch = Stopwatch.StartNew();
    using HttpResponseMessage response = await http.SendAsync(
        Post("/api/ai/generate", token, new { example.Purpose, example.BudgetEur }));
    stopwatch.Stop();

    var run = new Run
    {
        ExampleId = example.Id, Repeat = number, Tenant = example.Tenant, BudgetEur = example.BudgetEur,
        Feasible = example.Feasible, RequiresGpu = example.RequiresGpu, ElapsedMs = stopwatch.ElapsedMilliseconds
    };

    if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
    {
        run.Status = "Unavailable";
        run.Detail = (await response.Content.ReadFromJsonAsync<Problem>(json))?.Detail;
        return run;
    }

    response.EnsureSuccessStatusCode();
    GenerateResponse result = (await response.Content.ReadFromJsonAsync<GenerateResponse>(json))!;
    run.Status = result.Status;
    run.Attempts = result.Attempts.Select(a => new AttemptSummary(a.Number, a.Outcome, a.Problems)).ToList();
    run.EngineStatus = result.Check?.Status;
    run.TotalPriceEur = result.Check?.TotalPriceEur;

    if (result.Status == "Accepted" && result.Build is JsonElement build && result.Check is not null)
    {
        run.HasGpu = build.TryGetProperty("gpuId", out JsonElement gpu) && gpu.ValueKind == JsonValueKind.String;

        // Independent re-check: send the returned build to the normal check endpoint, exactly as a user would.
        using HttpResponseMessage check = await http.SendAsync(Post("/api/compatibility/check", token, build));
        CheckResponse? recheck = check.IsSuccessStatusCode ? await check.Content.ReadFromJsonAsync<CheckResponse>(json) : null;
        run.RecheckPassed = recheck is not null
            && recheck.Status != "Rejected"
            && recheck.TotalPriceEur <= example.BudgetEur
            && recheck.Status == result.Check.Status
            && recheck.RequiredPsuWatts == result.Check.RequiredPsuWatts
            && recheck.TotalPriceEur == result.Check.TotalPriceEur;
    }

    return run;
}

async Task<string> LoginAsync(string userName)
{
    using HttpResponseMessage response = await http.PostAsJsonAsync("/api/auth/login", new { userName, password });
    response.EnsureSuccessStatusCode();
    return (await response.Content.ReadFromJsonAsync<LoginResponse>(json))!.Token;
}

static HttpRequestMessage Post(string path, string token, object body)
{
    var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    return request;
}

// ---- Report ----

string Markdown()
{
    var md = new StringBuilder();
    md.AppendLine("# AI build generator — evaluation");
    md.AppendLine();
    md.AppendLine($"Generated by `tools/AdvancedPCBuilder.AiEval` on {started:yyyy-MM-dd HH:mm} (do not edit by hand: run the tool again).");
    md.AppendLine("Every run with every model answer, its outcome and the problems found: [results.json](results.json).");
    md.AppendLine("Earlier run, before the retry prompt listed all previous answers: [EVALUATION-run1.md](EVALUATION-run1.md).");
    md.AppendLine();
    md.AppendLine("## What is evaluated");
    md.AppendLine();
    md.AppendLine("`POST /api/ai/generate { purpose, budgetEur }`: the model (Gemini) proposes a build from the caller's tenant catalog;");
    md.AppendLine("the server checks the answer (JSON format → IDs of this tenant with the right types → compatibility engine → budget)");
    md.AppendLine("and sends the problems back to the model, up to `Ai:MaxAttempts` answers. Result: **Accepted** (an engine-checked");
    md.AppendLine("build) or **Failed** (no build). Examples: [`examples.json`](../../tools/AdvancedPCBuilder.AiEval/examples.json) —");
    md.AppendLine("both tenants, typical purposes, tight budgets and two impossible budgets (below the cheapest valid build).");
    md.AppendLine();
    md.AppendLine("## Criteria and result");
    md.AppendLine();
    md.AppendLine("| Criterion | Definition | Target | Result | Verdict |");
    md.AppendLine("|---|---|---|---|---|");
    foreach (Criterion criterion in criteria)
    {
        md.AppendLine($"| {criterion.Name} | {criterion.Definition} | {criterion.Target} | {criterion.Result} | **{(criterion.Passed ? "PASS" : "FAIL")}** |");
    }
    md.AppendLine();

    md.AppendLine("## Conditions");
    md.AppendLine();
    md.AppendLine("| | |");
    md.AppendLine("|---|---|");
    md.AppendLine($"| Model | {model} |");
    md.AppendLine("| Generator | API defaults: `Ai:MaxAttempts` 3, `Ai:TimeoutSeconds` 60 (`appsettings.json`) |");
    md.AppendLine($"| System | {baseUrl} (docker compose: PostgreSQL, Redis, API, nginx), seeded catalogs and PSU policy 20 / 10 |");
    md.AppendLine($"| Runs | {examples.Count} examples × {repeat} = {runs.Count} runs; {runs.Count(run => run.Status == "Unavailable")} unavailable (not counted) |");
    md.AppendLine($"| Code | commit {GitCommit()} |");
    md.AppendLine();

    md.AppendLine("## Invalid model answers: detected and handled");
    md.AppendLine();
    List<AttemptSummary> allAttempts = answered.SelectMany(run => run.Attempts).ToList();
    md.AppendLine($"Model answers in total: {allAttempts.Count}. Outcome of each answer:");
    md.AppendLine();
    md.AppendLine("| Outcome | Answers | Meaning |");
    md.AppendLine("|---|---|---|");
    foreach ((string outcome, string meaning) in new[]
    {
        ("Accepted", "passed every check"),
        ("InvalidFormat", "not JSON, or no \"build\" object"),
        ("InvalidComponents", "missing part, unknown / other tenant's ID, wrong type or quantity"),
        ("Rejected", "the engine found at least one Error"),
        ("OverBudget", "compatible, but above the budget"),
    })
    {
        md.AppendLine($"| {outcome} | {allAttempts.Count(a => a.Outcome == outcome)} | {meaning} |");
    }
    md.AppendLine();
    int firstTry = answered.Count(run => run.Status == "Accepted" && run.Attempts.Count == 1);
    int afterFeedback = answered.Count(run => run.Status == "Accepted" && run.Attempts.Count > 1);
    md.AppendLine($"- Accepted on the first answer: {firstTry} of {answered.Count} runs; accepted only after feedback on an invalid answer: {afterFeedback}.");
    md.AppendLine($"- Failed (no build returned): {answered.Count(run => run.Status == "Failed")} runs — of them on impossible examples: {infeasible.Count(run => run.Status == "Failed")}.");
    md.AppendLine($"- Every invalid answer was caught by the server before reaching the user: Accepted results come only from answers that passed the engine and the budget (K1 re-checks this from outside).");
    md.AppendLine();

    md.AppendLine("## Per example");
    md.AppendLine();
    md.AppendLine("| Example | Tenant | Budget € | Feasible | Accepted | Failed | Avg. answers | Prices of accepted builds € |");
    md.AppendLine("|---|---|---|---|---|---|---|---|");
    foreach (Example example in examples)
    {
        List<Run> mine = answered.Where(run => run.ExampleId == example.Id).ToList();
        string averageAnswers = mine.Count == 0 ? "—" : mine.Average(run => run.Attempts.Count).ToString("0.0", CultureInfo.InvariantCulture);
        string prices = string.Join(", ", mine.Where(run => run.TotalPriceEur is not null).Select(run => run.TotalPriceEur));
        md.AppendLine($"| {example.Id} | {example.Tenant} | {example.BudgetEur} | {(example.Feasible ? "yes" : "no")} | {mine.Count(run => run.Status == "Accepted")} | {mine.Count(run => run.Status == "Failed")} | {averageAnswers} | {(prices.Length == 0 ? "—" : prices)} |");
    }
    md.AppendLine();

    md.AppendLine("## Every run");
    md.AppendLine();
    md.AppendLine("| Run | Result | Model answers | Engine status | Price € | Re-check | Time s |");
    md.AppendLine("|---|---|---|---|---|---|---|");
    foreach (Run run in runs)
    {
        string recheck = run.RecheckPassed switch { true => "ok", false => "**FAILED**", null => "—" };
        string seconds = (run.ElapsedMs / 1000.0).ToString("0.0", CultureInfo.InvariantCulture);
        string answers = run.Status == "Unavailable" ? run.Detail ?? "" : string.Join(" → ", run.Attempts.Select(a => a.Outcome));
        md.AppendLine($"| {run.ExampleId} #{run.Repeat} | {run.Status} | {answers} | {run.EngineStatus ?? "—"} | {run.TotalPriceEur?.ToString(CultureInfo.InvariantCulture) ?? "—"} | {recheck} | {seconds} |");
    }
    md.AppendLine();

    md.AppendLine("## When the generator's result can be trusted");
    md.AppendLine();
    md.AppendLine("- **Compatibility and budget of an Accepted build: yes.** The model only proposes; the build is accepted only after the");
    md.AppendLine("  same resolver and engine as a manual check said it is not Rejected, and the tenant's prices are within the budget");
    md.AppendLine("  (K1 confirms it from outside). Warnings are allowed and shown with the build.");
    md.AppendLine("- **Failed: the request may still be possible.** Failed means that no answer within `Ai:MaxAttempts` passed, not that no");
    md.AppendLine("  build exists; the user can try again, raise the budget or build manually on the Check page.");
    md.AppendLine("- **Fit to the purpose and value for money: not guaranteed.** They are judged by the model only; K4 checks one simple");
    md.AppendLine("  purpose rule (a gaming PC has a GPU). The build is a starting point that a person reviews (Stage 1: \"pradinė komplektacija\").");
    md.AppendLine("- **The explanation text: no.** It is the model's own words and is not checked; it may mention things the catalog does");
    md.AppendLine("  not contain (e.g. a RAM capacity). Only the build and the report come from the system.");
    md.AppendLine("- The checks themselves are deterministic and covered by unit tests with a scripted fake model");
    md.AppendLine("  (`BuildGeneratorServiceTests`, `AiGenerateApiTests`): every kind of invalid answer is detected, fed back and retried.");
    md.AppendLine();

    md.AppendLine("## Reproduce");
    md.AppendLine();
    md.AppendLine("```");
    md.AppendLine("# GEMINI_API_KEY (and optionally GEMINI_MODEL) in .env, then:");
    md.AppendLine("docker compose up --build -d --wait");
    md.AppendLine($"dotnet run --project tools/AdvancedPCBuilder.AiEval -- --repeat {repeat}");
    md.AppendLine("```");
    md.AppendLine();
    md.AppendLine("The model is not deterministic: a new run gives similar, not identical numbers. The invalid-answer handling itself is");
    md.AppendLine("reproduced exactly by `dotnet test --filter \"FullyQualifiedName~BuildGenerator|FullyQualifiedName~AiGenerate\"`.");
    return md.ToString();
}

// ---- Small helpers ----

string? Argument(string name)
{
    int index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

static string Rate(int part, int total) =>
    total == 0 ? "no runs" : $"{(double)part / total:P0} ({part} / {total})";

static string FindRepoRoot()
{
    var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AdvancedPCBuilder.slnx")))
    {
        directory = directory.Parent;
    }

    return directory?.FullName ?? throw new InvalidOperationException("Run the tool inside the repository.");
}

/// <summary>The KEY=value lines of .env (comments and empty lines skipped); empty when there is no .env.</summary>
static Dictionary<string, string> ReadDotEnv(string path) =>
    !File.Exists(path)
        ? []
        : File.ReadAllLines(path)
            .Where(line => line.Contains('=') && !line.TrimStart().StartsWith('#'))
            .Select(line => line.Split('=', 2))
            .ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim());

static string GitCommit()
{
    try
    {
        var process = Process.Start(new ProcessStartInfo("git", "rev-parse --short HEAD") { RedirectStandardOutput = true })!;
        string commit = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return commit.Length > 0 ? commit : "unknown";
    }
    catch (Exception)
    {
        return "unknown";
    }
}

// ---- JSON shapes (only the fields the tool uses; enums arrive as strings) ----

record Example(string Id, string Tenant, string Purpose, int BudgetEur, bool Feasible, bool RequiresGpu = false);

record LoginResponse(string Token);

record Problem(string? Title, string? Detail);

record CheckResponse(string Status, int RequiredPsuWatts, int TotalPriceEur);

record AttemptResponse(int Number, string Outcome, List<string> Problems);

record GenerateResponse(string Status, JsonElement? Build, CheckResponse? Check, List<AttemptResponse> Attempts);

record AttemptSummary(int Number, string Outcome, List<string> Problems);

record Criterion(string Name, string Definition, string Target, string Result, bool Passed);

/// <summary>One run of one example, as written to results.json.</summary>
class Run
{
    public string ExampleId { get; init; } = "";
    public int Repeat { get; init; }
    public string Tenant { get; init; } = "";
    public int BudgetEur { get; init; }
    public bool Feasible { get; init; }
    public bool RequiresGpu { get; init; }
    public string Status { get; set; } = "";
    public string? Detail { get; set; }
    public List<AttemptSummary> Attempts { get; set; } = [];
    public string? EngineStatus { get; set; }
    public int? TotalPriceEur { get; set; }
    public bool HasGpu { get; set; }
    public bool? RecheckPassed { get; set; }
    public long ElapsedMs { get; set; }
}

using System.Text.Json;
using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>Settings of the AI generator (configuration "Ai:MaxAttempts").</summary>
/// <param name="MaxAttempts">How many model answers are tried before giving up (1–5).</param>
public sealed record BuildGeneratorSettings(int MaxAttempts)
{
    /// <summary>Throws at startup on a value that is not a whole number from 1 to 5.</summary>
    public static BuildGeneratorSettings Parse(string? maxAttempts)
    {
        if (!int.TryParse(maxAttempts, out int attempts) || attempts is < 1 or > 5)
        {
            throw new InvalidOperationException($"Ai:MaxAttempts must be a whole number from 1 to 5 (was '{maxAttempts}').");
        }

        return new BuildGeneratorSettings(attempts);
    }
}

/// <summary>
/// Use case "AI build generator" (Stage 1 §2: the user gives a purpose and a budget, the AI proposes a build).
/// The model only PROPOSES; this service decides. Each answer goes through the same checks as a user's build:
///   1. format: JSON with a "build" object;
///   2. <see cref="CompatibilityCheckService"/>: every ID in this tenant's catalog with the right type, then the engine;
///   3. engine status not Rejected (warnings are allowed); 4. total price within the budget.
/// A failed answer's problems are sent back to the model, up to <see cref="BuildGeneratorSettings.MaxAttempts"/> times.
/// Result: Accepted with the checked build and its report, or Failed with the reasons of every attempt.
/// </summary>
public sealed class BuildGeneratorService
{
    public const int MaxPurposeLength = 500;
    public const int MaxBudgetEur = ComponentCatalogService.MaxPriceEur;

    /// <summary>Longer model answers are cut in the result and in the feedback prompt (they are never needed whole).</summary>
    public const int MaxStoredAnswerLength = 4000;

    private readonly IBuildSuggestionClient _client;
    private readonly IComponentCatalog _catalog;
    private readonly ITenantSettingsStore _settings;
    private readonly PowerEstimates _estimates;
    private readonly CompatibilityCheckService _checker;
    private readonly BuildGeneratorSettings _generatorSettings;

    public BuildGeneratorService(
        IBuildSuggestionClient client,
        IComponentCatalog catalog,
        ITenantSettingsStore settings,
        PowerEstimates estimates,
        CompatibilityCheckService checker,
        BuildGeneratorSettings generatorSettings)
    {
        _client = client;
        _catalog = catalog;
        _settings = settings;
        _estimates = estimates;
        _checker = checker;
        _generatorSettings = generatorSettings;
    }

    /// <exception cref="AiUnavailableException">The model cannot be used (the API answers 503).</exception>
    public async Task<ValidationResult<BuildGenerationResult>> GenerateAsync(
        string? purpose, int? budgetEur, CancellationToken cancellationToken = default)
    {
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(purpose))
        {
            errors.Add("purpose", "purpose is required.");
        }
        else if (purpose.Trim().Length > MaxPurposeLength)
        {
            errors.Add("purpose", $"purpose must be at most {MaxPurposeLength} characters.");
        }

        if (budgetEur is null or < 1 or > MaxBudgetEur)
        {
            errors.Add("budgetEur", $"budgetEur must be between 1 and {MaxBudgetEur}.");
        }

        if (errors.HasErrors)
        {
            return ValidationResult<BuildGenerationResult>.Failure(errors.ToDictionary());
        }

        // The current tenant's catalog and policy only (tenant-scoped ports), so the model never sees other shops' parts.
        IReadOnlyList<CatalogComponent> catalog = await _catalog.ListAsync(null, cancellationToken);
        PowerPolicy policy = await _settings.GetPowerPolicyAsync(cancellationToken);

        var attempts = new List<GenerationAttempt>();
        for (int number = 1; number <= _generatorSettings.MaxAttempts; number++)
        {
            string prompt = BuildPrompt.Create(purpose!.Trim(), budgetEur!.Value, catalog, policy, _estimates, attempts);
            string answer = await _client.SuggestAsync(prompt, cancellationToken);

            (GenerationAttempt attempt, CheckResult? check, string? explanation) =
                await EvaluateAsync(number, answer, budgetEur.Value, cancellationToken);
            attempts.Add(attempt);

            if (attempt.Outcome == AttemptOutcome.Accepted)
            {
                return ValidationResult<BuildGenerationResult>.Success(
                    new BuildGenerationResult(GenerationStatus.Accepted, attempt.Build, check, explanation, attempts));
            }
        }

        return ValidationResult<BuildGenerationResult>.Success(
            new BuildGenerationResult(GenerationStatus.Failed, null, null, null, attempts));
    }

    /// <summary>Checks one model answer. The check result is returned only for an accepted answer.</summary>
    private async Task<(GenerationAttempt Attempt, CheckResult? Check, string? Explanation)> EvaluateAsync(
        int number, string answer, int budgetEur, CancellationToken cancellationToken)
    {
        string shortAnswer = answer.Length <= MaxStoredAnswerLength ? answer : answer[..MaxStoredAnswerLength] + " …";

        // 1. Format.
        ModelAnswer? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<ModelAnswer>(answer, BuildPrompt.Json);
        }
        catch (JsonException exception)
        {
            return (NotAccepted(AttemptOutcome.InvalidFormat, [$"The answer is not valid JSON ({exception.Message})."], null), null, null);
        }

        if (parsed?.Build is null)
        {
            return (NotAccepted(AttemptOutcome.InvalidFormat, ["The answer has no \"build\" object."], null), null, null);
        }

        BuildRequest build = parsed.Build with { Storage = parsed.Build.Storage ?? [] };

        // 2. Catalog and engine: exactly the same use case as a user's "Check" (tenant's IDs, types, quantities, rules).
        ValidationResult<CheckResult> checkResult = await _checker.CheckAsync(build, cancellationToken);
        if (!checkResult.IsValid)
        {
            List<string> invalid = checkResult.Errors
                .SelectMany(pair => pair.Value.Select(message => $"{pair.Key}: {message}"))
                .ToList();
            return (NotAccepted(AttemptOutcome.InvalidComponents, invalid, build), null, null);
        }

        CheckResult check = checkResult.Value!;
        var problems = new List<string>();

        // 3. Compatibility: every Error of the report (warnings do not block).
        problems.AddRange(check.Report.Issues
            .Where(issue => issue.Severity == Severity.Error)
            .Select(issue => $"{issue.RuleCode}: {issue.Message}"));

        // 4. Budget.
        if (check.TotalPriceEur > budgetEur)
        {
            problems.Add($"BUDGET: the total price {check.TotalPriceEur} EUR is over the budget of {budgetEur} EUR by {check.TotalPriceEur - budgetEur} EUR.");
        }

        if (problems.Count > 0)
        {
            AttemptOutcome outcome = check.Report.Status == CompatibilityStatus.Rejected
                ? AttemptOutcome.Rejected
                : AttemptOutcome.OverBudget;
            return (NotAccepted(outcome, problems, build), null, null);
        }

        return (new GenerationAttempt(number, AttemptOutcome.Accepted, [], shortAnswer, build), check, parsed.Explanation);

        GenerationAttempt NotAccepted(AttemptOutcome outcome, IReadOnlyList<string> reasons, BuildRequest? parsedBuild) =>
            new(number, outcome, reasons, shortAnswer, parsedBuild);
    }

    /// <summary>The JSON shape the model is asked for (<see cref="BuildPrompt.AnswerFormat"/>).</summary>
    private sealed record ModelAnswer(BuildRequest? Build, string? Explanation);
}

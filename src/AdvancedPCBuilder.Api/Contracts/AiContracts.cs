using AdvancedPCBuilder.Core.Application;

namespace AdvancedPCBuilder.Api.Contracts;

/// <summary>POST /api/ai/generate body, e.g. { "purpose": "Gaming PC for 1440p", "budgetEur": 1500 }. Nullable: missing → 400.</summary>
public sealed record GenerateBuildRequest(string? Purpose, int? BudgetEur);

/// <summary>
/// POST /api/ai/generate answer. Accepted: <c>build</c> (the same shape as POST /api/compatibility/check) and
/// <c>check</c> (the engine's report of exactly that build, with the total price). Failed: both null.
/// <c>attempts</c> always lists every model answer and why it was or was not accepted.
/// </summary>
public sealed record GenerateBuildResponse(
    GenerationStatus Status,
    BuildRequest? Build,
    CheckResponse? Check,
    string? Explanation,
    IReadOnlyList<GenerationAttemptResponse> Attempts)
{
    public static GenerateBuildResponse From(BuildGenerationResult result) => new(
        result.Status,
        result.Build,
        result.Check is null ? null : CheckResponse.From(result.Check),
        result.Explanation,
        result.Attempts.Select(GenerationAttemptResponse.From).ToList());
}

/// <summary>One model answer: its outcome (Accepted, InvalidFormat, InvalidComponents, Rejected, OverBudget), the problems and the raw text.</summary>
public sealed record GenerationAttemptResponse(
    int Number,
    AttemptOutcome Outcome,
    IReadOnlyList<string> Problems,
    string Answer,
    BuildRequest? Build)
{
    public static GenerationAttemptResponse From(GenerationAttempt attempt) =>
        new(attempt.Number, attempt.Outcome, attempt.Problems, attempt.Answer, attempt.Build);
}

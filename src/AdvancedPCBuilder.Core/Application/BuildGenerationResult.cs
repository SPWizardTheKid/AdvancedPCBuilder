namespace AdvancedPCBuilder.Core.Application;

/// <summary>Overall result of the AI build generator.</summary>
public enum GenerationStatus
{
    /// <summary>The engine checked the build: not Rejected, and within the budget.</summary>
    Accepted,

    /// <summary>No attempt produced an acceptable build. No build is returned.</summary>
    Failed
}

/// <summary>What happened to one model answer. Checked in this order; the first failing check decides.</summary>
public enum AttemptOutcome
{
    /// <summary>The build passed every check.</summary>
    Accepted,

    /// <summary>Not JSON, or JSON without a "build" object.</summary>
    InvalidFormat,

    /// <summary>The build request is invalid: missing part, unknown or other tenant's ID, wrong type, bad quantity.</summary>
    InvalidComponents,

    /// <summary>The engine rejected the build (at least one Error issue).</summary>
    Rejected,

    /// <summary>Compatible, but the total price is above the budget.</summary>
    OverBudget
}

/// <summary>One model answer and the verdict on it.</summary>
/// <param name="Answer">The model's raw text (shortened to <see cref="BuildGeneratorService.MaxStoredAnswerLength"/>).</param>
/// <param name="Build">The parsed build, when the answer had one.</param>
/// <param name="Problems">Why the answer was not accepted (sent back to the model as feedback); empty when accepted.</param>
public sealed record GenerationAttempt(
    int Number,
    AttemptOutcome Outcome,
    IReadOnlyList<string> Problems,
    string Answer,
    BuildRequest? Build);

/// <summary>
/// Result of "generate a build". <c>Build</c> and <c>Check</c> are set only when <c>Status</c> is Accepted, and then
/// <c>Check</c> is the engine's report of exactly that build: the generator never returns an unchecked build.
/// </summary>
public sealed record BuildGenerationResult(
    GenerationStatus Status,
    BuildRequest? Build,
    CheckResult? Check,
    string? Explanation,
    IReadOnlyList<GenerationAttempt> Attempts);

namespace AdvancedPCBuilder.Core.Domain.Compatibility;

/// <summary>
/// One compatibility rule (Strategy pattern). Each rule checks one thing and returns zero or more
/// issues. New rules are added as new classes; the engine does not change (Open/Closed).
/// </summary>
public interface ICompatibilityRule
{
    /// <summary>Rule code from <see cref="RuleCodes"/>, e.g. "R5-PSU-POWER".</summary>
    string Code { get; }

    /// <summary>
    /// Returns the issues found in <c>context.Build</c>; empty when the rule passes or does not apply.
    /// Most rules use only the build; R5 also uses the tenant's <c>context.Policy</c>.
    /// </summary>
    IEnumerable<CompatibilityIssue> Evaluate(CompatibilityContext context);
}

using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Core.Tests.Fixtures;

namespace AdvancedPCBuilder.Core.Tests.Engine;

/// <summary>The single rule list: every rule code has exactly one registered rule.</summary>
public class CompatibilityRulesTests
{
    [Fact]
    public void CreateDefault_HasExactlyOneRulePerRuleCode()
    {
        IEnumerable<string> registered = CompatibilityRules.CreateDefault(TestEngine.Power()).Select(rule => rule.Code);

        // All public constants of RuleCodes, e.g. "R1-FORM-FACTOR". A rule class that is written but not
        // added to CompatibilityRules (or a code without a rule) makes this test fail.
        IEnumerable<string> allCodes = typeof(RuleCodes).GetFields().Select(field => (string)field.GetValue(null)!);

        Assert.Equal(allCodes.Order(), registered.Order());
    }
}

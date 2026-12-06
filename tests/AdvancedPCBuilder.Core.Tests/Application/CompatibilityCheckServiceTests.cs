using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Build;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Core.Tests.Fixtures;

namespace AdvancedPCBuilder.Core.Tests.Application;

public class CompatibilityCheckServiceTests
{
    [Fact]
    public async Task InvalidRequest_ReturnsErrors_AndNoRuleIsExecuted()
    {
        var countingRule = new CountingRule();
        var engine = new CompatibilityEngine([countingRule], TestEngine.Power());
        var service = new CompatibilityCheckService(new BuildResolver(new FakeComponentCatalog()), new FakeTenantSettingsStore(), engine);

        ValidationResult<CheckResult> result = await service.CheckAsync(TestRequests.S1 with { CpuId = null });

        Assert.False(result.IsValid);
        Assert.Null(result.Value);
        Assert.Equal(0, countingRule.Calls);
    }

    [Fact]
    public async Task RejectedBuild_IsAValidResult_NotAValidationError()
    {
        var service = new CompatibilityCheckService(new BuildResolver(new FakeComponentCatalog()), new FakeTenantSettingsStore(), TestEngine.Create());

        ValidationResult<CheckResult> result = await service.CheckAsync(TestRequests.S7);

        Assert.True(result.IsValid);
        Assert.Equal(CompatibilityStatus.Rejected, result.Value!.Report.Status);
        Assert.Equal(600, result.Value.Report.RequiredPsuWatts);
        Assert.Equal([RuleCodes.CoolerHeight, RuleCodes.PsuPower], result.Value.Report.Issues.Select(i => i.RuleCode));
    }

    [Fact]
    public async Task UsesTheTenantsPolicy_Margin25_S1Requires432W()
    {
        var settings = new FakeTenantSettingsStore(new PowerPolicy(SafetyMarginPercent: 25, WarningHeadroomPercent: 10));
        var service = new CompatibilityCheckService(new BuildResolver(new FakeComponentCatalog()), settings, TestEngine.Create());

        ValidationResult<CheckResult> result = await service.CheckAsync(TestRequests.S1);

        Assert.Equal(CompatibilityStatus.Approved, result.Value!.Report.Status);
        Assert.Equal(432, result.Value.Report.RequiredPsuWatts);   // 414 with the spec policy
    }

    /// <summary>Test double: counts how often the engine called it.</summary>
    private sealed class CountingRule : ICompatibilityRule
    {
        public int Calls { get; private set; }

        public string Code => "TEST-COUNTER";

        public IEnumerable<CompatibilityIssue> Evaluate(CompatibilityContext context)
        {
            Calls++;
            return [];
        }
    }
}

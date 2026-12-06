using AdvancedPCBuilder.Core.Domain.Build;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Core.Domain.Compatibility.Rules;
using AdvancedPCBuilder.Core.Domain.Components;
using AdvancedPCBuilder.Core.Tests.Fixtures;
using static AdvancedPCBuilder.Core.Tests.Fixtures.TestComponents;

namespace AdvancedPCBuilder.Core.Tests.Rules;

/// <summary>R9-GPU-CONNECTORS (Stage 3 extension). Connector data is optional: without it the rule is skipped.</summary>
public class GpuPowerConnectorRuleTests
{
    private readonly GpuPowerConnectorRule _rule = new();

    private static BuildSpecification Build(int boardPowerW, PowerConnectors? gpuNeeds, PowerConnectors? psuHas) =>
        TestBuild.ValidBaseline()
            .WithGpu(new GpuSpec(LengthMm: 270, BoardPowerW: boardPowerW, gpuNeeds))
            .WithPsu(new PsuSpec(Wattage: 850, psuHas))
            .Build();

    private static PowerConnectors EightPin(int count) => new(EightPin: count, SixteenPin: 0);

    private static readonly PowerConnectors SixteenPin = new(EightPin: 0, SixteenPin: 1);

    [Fact]
    public void NoGpu_IsSkipped()
    {
        var build = TestBuild.ValidBaseline().WithGpu(null).WithPsu(new PsuSpec(850, EightPin(0))).Build();

        Assert.Empty(_rule.Evaluate(SpecContext(build)));
    }

    [Fact]
    public void StageTwoSpecsWithoutConnectorData_AreSkipped()
    {
        // S1 as in Stage 2: neither the GPU nor the PSU has connector data.
        Assert.Empty(_rule.Evaluate(SpecContext(TestBuild.ValidBaseline().Build())));
        Assert.Empty(_rule.Evaluate(SpecContext(Build(200, gpuNeeds: EightPin(3), psuHas: null))));
        Assert.Empty(_rule.Evaluate(SpecContext(Build(200, gpuNeeds: null, psuHas: EightPin(0)))));
    }

    [Fact]
    public void EnoughEightPin_Passes()
    {
        // needs 2 <= has 2
        Assert.Empty(_rule.Evaluate(SpecContext(Build(250, gpuNeeds: EightPin(2), psuHas: EightPin(2)))));
    }

    [Fact]
    public void MissingEightPin_IsError()
    {
        // needs 3 > has 2
        CompatibilityIssue issue = Assert.Single(_rule.Evaluate(SpecContext(Build(320, gpuNeeds: EightPin(3), psuHas: EightPin(2)))));

        Assert.Equal(RuleCodes.GpuConnectors, issue.RuleCode);
        Assert.Equal(Severity.Error, issue.Severity);
        Assert.Equal(3, issue.Actual);
        Assert.Equal(2, issue.Limit);
        Assert.Equal(1, issue.Difference);
    }

    [Fact]
    public void NativeSixteenPin_Passes()
    {
        Assert.Empty(_rule.Evaluate(SpecContext(Build(425, gpuNeeds: SixteenPin, psuHas: new PowerConnectors(2, 1)))));
    }

    [Fact]
    public void SixteenPinViaAdapter_EnoughSpareEightPin_IsWarning()
    {
        // ⌈425 / 150⌉ = 3 plugs <= 4 spare
        CompatibilityIssue issue = Assert.Single(_rule.Evaluate(SpecContext(Build(425, gpuNeeds: SixteenPin, psuHas: EightPin(4)))));

        Assert.Equal(RuleCodes.GpuConnectors, issue.RuleCode);
        Assert.Equal(Severity.Warning, issue.Severity);
        Assert.Equal(3, issue.Actual);
        Assert.Equal(4, issue.Limit);
        Assert.Null(issue.Difference);
    }

    [Fact]
    public void SixteenPinViaAdapter_TooFewSpareEightPin_IsError()
    {
        // ⌈425 / 150⌉ = 3 plugs > 2 spare
        CompatibilityIssue issue = Assert.Single(_rule.Evaluate(SpecContext(Build(425, gpuNeeds: SixteenPin, psuHas: EightPin(2)))));

        Assert.Equal(Severity.Error, issue.Severity);
        Assert.Equal(3, issue.Actual);
        Assert.Equal(2, issue.Limit);
        Assert.Equal(1, issue.Difference);
    }

    [Theory]
    [InlineData(450, Severity.Warning)]   // ⌈450 / 150⌉ = 3 plugs <= 3 spare
    [InlineData(451, Severity.Error)]     // ⌈451 / 150⌉ = 4 plugs >  3 spare
    public void AdapterPlugs_AreRoundedUp_AtTheBoundary(int boardPowerW, Severity expected)
    {
        CompatibilityIssue issue = Assert.Single(_rule.Evaluate(SpecContext(Build(boardPowerW, gpuNeeds: SixteenPin, psuHas: EightPin(3)))));

        Assert.Equal(expected, issue.Severity);
    }

    [Fact]
    public void AdapterUsesOnlyEightPinCablesTheGpuDoesNotNeedItself()
    {
        // GPU: 1 × 8-pin + 1 × 16-pin, 300 W -> adapter 2 plugs; PSU 2 × 8-pin -> 1 spare after the GPU's own 8-pin.
        CompatibilityIssue issue = Assert.Single(_rule.Evaluate(SpecContext(Build(300, gpuNeeds: new PowerConnectors(1, 1), psuHas: EightPin(2)))));

        Assert.Equal(Severity.Error, issue.Severity);
        Assert.Equal(2, issue.Actual);
        Assert.Equal(1, issue.Limit);
        Assert.Equal(1, issue.Difference);
    }

    [Fact]
    public void MissingBothConnectorTypes_ReportsTwoErrors()
    {
        // 8-pin: needs 2 > has 1; 16-pin: adapter 3 plugs > 0 spare.
        var issues = _rule.Evaluate(SpecContext(Build(425, gpuNeeds: new PowerConnectors(2, 1), psuHas: EightPin(1)))).ToList();

        Assert.Equal(2, issues.Count);
        Assert.All(issues, issue => Assert.Equal(Severity.Error, issue.Severity));
        Assert.Equal([1, 3], issues.Select(issue => issue.Difference));
    }

    [Fact]
    public void Engine_RunsR9TogetherWithTheOtherRules()
    {
        // S1 (Approved in Stage 2) with a 3 × 8-pin GPU on a 2 × 8-pin PSU: only R9 changes the result.
        var build = TestBuild.ValidBaseline()
            .WithGpu(Gpu200_270 with { PowerConnectors = EightPin(3) })
            .WithPsu(Psu600 with { PowerConnectors = EightPin(2) })
            .Build();

        CompatibilityReport report = TestEngine.Create().Check(build, SpecPolicy);

        Assert.Equal(CompatibilityStatus.Rejected, report.Status);
        Assert.Equal(414, report.RequiredPsuWatts);
        CompatibilityIssue issue = Assert.Single(report.Issues);
        Assert.Equal(RuleCodes.GpuConnectors, issue.RuleCode);
    }
}

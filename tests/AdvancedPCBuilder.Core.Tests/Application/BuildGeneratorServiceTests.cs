using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using AdvancedPCBuilder.Core.Tests.Fixtures;
using static AdvancedPCBuilder.Core.Tests.Fixtures.ScriptedSuggestionClient;

namespace AdvancedPCBuilder.Core.Tests.Application;

/// <summary>
/// The AI build generator with a scripted fake model: every kind of invalid answer is detected, fed back and
/// retried; only an engine-checked build within the budget is ever returned.
/// Fake catalog: techshop IDs, every part costs 100 EUR, so S1 (9 parts incl. 2 RAM modules) costs 900 EUR.
/// </summary>
public class BuildGeneratorServiceTests
{
    private const string Purpose = "Gaming PC";

    /// <summary>S1 without GPU and SSD: still valid, 700 EUR.</summary>
    private static readonly BuildRequest CheapS1 = TestRequests.S1 with { GpuId = null, Storage = [] };

    private static BuildGeneratorService Service(IBuildSuggestionClient client, int maxAttempts = 3)
    {
        var catalog = new FakeComponentCatalog();
        var settings = new FakeTenantSettingsStore();
        var checker = new CompatibilityCheckService(new BuildResolver(catalog), settings, TestEngine.Create());
        return new BuildGeneratorService(
            client, catalog, settings, TestComponents.SpecPowerEstimates, checker, new BuildGeneratorSettings(maxAttempts));
    }

    private static async Task<BuildGenerationResult> GenerateAsync(ScriptedSuggestionClient client, int budgetEur, int maxAttempts = 3)
    {
        ValidationResult<BuildGenerationResult> result = await Service(client, maxAttempts).GenerateAsync(Purpose, budgetEur);
        Assert.True(result.IsValid);
        return result.Value!;
    }

    [Fact]
    public async Task ValidFirstAnswer_IsAccepted_WithTheEnginesReportOfThatBuild()
    {
        var client = new ScriptedSuggestionClient(Answer(TestRequests.S1, "Balanced build."));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 1000);

        Assert.Equal(GenerationStatus.Accepted, result.Status);
        Assert.Equal(TestRequests.S1.CpuId, result.Build!.CpuId);
        Assert.Equal(CompatibilityStatus.Approved, result.Check!.Report.Status);
        Assert.Equal(414, result.Check.Report.RequiredPsuWatts);
        Assert.Equal(900, result.Check.TotalPriceEur);
        Assert.Equal("Balanced build.", result.Explanation);
        GenerationAttempt attempt = Assert.Single(result.Attempts);
        Assert.Equal(AttemptOutcome.Accepted, attempt.Outcome);
        Assert.Empty(attempt.Problems);
        Assert.Single(client.Prompts);
    }

    [Fact]
    public async Task NotJson_IsInvalidFormat_FedBack_AndRetried()
    {
        var client = new ScriptedSuggestionClient("Sure! Here is a great gaming PC: Ryzen + RTX.", Answer(TestRequests.S1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 1000);

        Assert.Equal(GenerationStatus.Accepted, result.Status);
        Assert.Equal([AttemptOutcome.InvalidFormat, AttemptOutcome.Accepted], result.Attempts.Select(a => a.Outcome));
        // The second prompt shows the model its previous answer and the problem.
        Assert.Contains("Sure! Here is a great gaming PC", client.Prompts[1]);
        Assert.Contains(result.Attempts[0].Problems[0], client.Prompts[1]);
    }

    [Theory]
    [InlineData("""{"explanation": "no build here"}""")]
    [InlineData("""{"build": null}""")]
    [InlineData("""[1, 2, 3]""")]
    [InlineData("")]
    public async Task JsonWithoutABuildObject_IsInvalidFormat(string badAnswer)
    {
        var client = new ScriptedSuggestionClient(badAnswer, Answer(TestRequests.S1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 1000);

        Assert.Equal(AttemptOutcome.InvalidFormat, result.Attempts[0].Outcome);
        Assert.Null(result.Attempts[0].Build);
        Assert.Equal(GenerationStatus.Accepted, result.Status);
    }

    [Fact]
    public async Task OtherTenantsOrUnknownIds_AreInvalidComponents()
    {
        // pm- is pcmeistrai's catalog: for techshop such an ID does not exist. "ts-cpu-9999" does not exist at all.
        BuildRequest foreign = TestRequests.S1 with { CpuId = "pm-cpu-65-am5", PsuId = "ts-psu-9999" };
        var client = new ScriptedSuggestionClient(Answer(foreign), Answer(TestRequests.S1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 1000);

        GenerationAttempt first = result.Attempts[0];
        Assert.Equal(AttemptOutcome.InvalidComponents, first.Outcome);
        Assert.Equal(2, first.Problems.Count);
        Assert.Contains(first.Problems, problem => problem.StartsWith("cpuId:"));
        Assert.Contains(first.Problems, problem => problem.StartsWith("psuId:"));
        Assert.Equal(GenerationStatus.Accepted, result.Status);
    }

    [Fact]
    public async Task ComponentOfTheWrongType_IsInvalidComponents()
    {
        BuildRequest wrongType = TestRequests.S1 with { GpuId = "ts-psu-600" };
        var client = new ScriptedSuggestionClient(Answer(wrongType), Answer(TestRequests.S1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 1000);

        Assert.Equal(AttemptOutcome.InvalidComponents, result.Attempts[0].Outcome);
        Assert.StartsWith("gpuId:", Assert.Single(result.Attempts[0].Problems));
    }

    [Fact]
    public async Task RejectedBuild_IsRetried_WithTheRuleCodesAsFeedback()
    {
        // S7: R2 (cooler 5 mm too high) and R5 (PSU short by 150 W).
        var client = new ScriptedSuggestionClient(Answer(TestRequests.S7), Answer(TestRequests.S1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 5000);

        GenerationAttempt first = result.Attempts[0];
        Assert.Equal(AttemptOutcome.Rejected, first.Outcome);
        Assert.Equal(2, first.Problems.Count);
        Assert.StartsWith(RuleCodes.CoolerHeight, first.Problems[0]);
        Assert.StartsWith(RuleCodes.PsuPower, first.Problems[1]);
        Assert.Contains(RuleCodes.CoolerHeight, client.Prompts[1]);
        Assert.Contains(RuleCodes.PsuPower, client.Prompts[1]);
        Assert.Equal(GenerationStatus.Accepted, result.Status);
    }

    [Fact]
    public async Task EveryRetryPrompt_ListsAllEarlierAnswersAndTheirProblems()
    {
        // Answer 1 Rejected (R2, R5), answer 2 over budget: the third prompt must still show answer 1's problems,
        // so the model does not go back to a mistake it was already told about (evaluation run 1).
        var client = new ScriptedSuggestionClient(Answer(TestRequests.S7), Answer(TestRequests.S1), Answer(CheapS1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 800);

        Assert.Equal(
            [AttemptOutcome.Rejected, AttemptOutcome.OverBudget, AttemptOutcome.Accepted],
            result.Attempts.Select(attempt => attempt.Outcome));
        string third = client.Prompts[2];
        Assert.Contains(RuleCodes.CoolerHeight, third);
        Assert.Contains(RuleCodes.PsuPower, third);
        Assert.Contains("BUDGET:", third);
        Assert.Contains(result.Attempts[0].Answer, third);
        Assert.Contains(result.Attempts[1].Answer, third);
    }

    [Fact]
    public async Task OverBudget_IsRetried_ThenACheaperBuildIsAccepted()
    {
        var client = new ScriptedSuggestionClient(Answer(TestRequests.S1), Answer(CheapS1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 800);

        GenerationAttempt first = result.Attempts[0];
        Assert.Equal(AttemptOutcome.OverBudget, first.Outcome);
        Assert.StartsWith("BUDGET:", Assert.Single(first.Problems));
        Assert.Equal(GenerationStatus.Accepted, result.Status);
        Assert.Equal(700, result.Check!.TotalPriceEur);
    }

    [Fact]
    public async Task PriceExactlyAtTheBudget_IsAccepted()
    {
        var client = new ScriptedSuggestionClient(Answer(TestRequests.S1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 900);

        Assert.Equal(GenerationStatus.Accepted, result.Status);
    }

    [Fact]
    public async Task RejectedAndOverBudget_ReportsBothProblems_OutcomeRejected()
    {
        var client = new ScriptedSuggestionClient(Answer(TestRequests.S7), Answer(CheapS1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 800);

        GenerationAttempt first = result.Attempts[0];
        Assert.Equal(AttemptOutcome.Rejected, first.Outcome);
        Assert.Equal(3, first.Problems.Count);   // R2, R5 and the budget
        Assert.StartsWith("BUDGET:", first.Problems[2]);
    }

    [Fact]
    public async Task WarningsDoNotBlock_TheBuildIsAcceptedWithItsWarnings()
    {
        // S1 on a 450 W PSU: required 414 W > 90 % of 450 W → R5 Warning only.
        var client = new ScriptedSuggestionClient(Answer(TestRequests.S1 with { PsuId = "ts-psu-450" }));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 1000);

        Assert.Equal(GenerationStatus.Accepted, result.Status);
        Assert.Equal(CompatibilityStatus.ApprovedWithWarnings, result.Check!.Report.Status);
    }

    [Fact]
    public async Task ThreeBadAnswers_Failed_WithEveryReason_AndNoBuild()
    {
        var client = new ScriptedSuggestionClient(
            "not json",
            Answer(TestRequests.S1 with { CpuId = "pm-cpu-65-am5" }),
            Answer(TestRequests.S7));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 5000);

        Assert.Equal(GenerationStatus.Failed, result.Status);
        Assert.Null(result.Build);
        Assert.Null(result.Check);
        Assert.Null(result.Explanation);
        Assert.Equal(
            [AttemptOutcome.InvalidFormat, AttemptOutcome.InvalidComponents, AttemptOutcome.Rejected],
            result.Attempts.Select(attempt => attempt.Outcome));
        Assert.Equal([1, 2, 3], result.Attempts.Select(attempt => attempt.Number));
        Assert.All(result.Attempts, attempt => Assert.NotEmpty(attempt.Problems));
        Assert.Equal(3, client.Prompts.Count);
    }

    [Fact]
    public async Task MaxAttempts_IsRespected()
    {
        var client = new ScriptedSuggestionClient("not json", Answer(TestRequests.S1));

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 1000, maxAttempts: 1);

        Assert.Equal(GenerationStatus.Failed, result.Status);
        Assert.Single(client.Prompts);
    }

    [Fact]
    public async Task FirstPrompt_HasThePurposeTheBudgetTheTenantsCatalogAndPolicy_ButNoFeedback()
    {
        var client = new ScriptedSuggestionClient(Answer(TestRequests.S1));

        await GenerateAsync(client, budgetEur: 1000);

        string prompt = client.Prompts[0];
        Assert.Contains(Purpose, prompt);
        Assert.Contains("1000 EUR", prompt);
        foreach (CatalogComponent component in await new FakeComponentCatalog().ListAsync(null))
        {
            Assert.Contains($"\"id\":\"{component.Id}\"", prompt);
        }
        Assert.Contains("× 120 / 100", prompt);   // the tenant's safety margin 20 %
        Assert.DoesNotContain("NOT accepted", prompt);
    }

    [Fact]
    public async Task MissingStorage_IsReturnedAsAnEmptyList()
    {
        string withoutStorage = """
            {"build": {"cpuId": "ts-cpu-65-am5", "motherboardId": "ts-mb-matx-am5", "ram": {"id": "ts-ram-ddr5-34", "quantity": 2},
                       "caseId": "ts-case-mid-360", "psuId": "ts-psu-600"}}
            """;
        var client = new ScriptedSuggestionClient(withoutStorage);

        BuildGenerationResult result = await GenerateAsync(client, budgetEur: 1000);

        Assert.Equal(GenerationStatus.Accepted, result.Status);
        Assert.NotNull(result.Build!.Storage);
        Assert.Empty(result.Build.Storage);
        Assert.Null(result.Explanation);
    }

    [Fact]
    public async Task InvalidPurposeOrBudget_Is400_AndTheModelIsNotCalled()
    {
        var client = new ScriptedSuggestionClient();

        ValidationResult<BuildGenerationResult> result = await Service(client).GenerateAsync("  ", 0);

        Assert.False(result.IsValid);
        Assert.Equal(["budgetEur", "purpose"], result.Errors.Keys.Order());
        Assert.Empty(client.Prompts);
    }

    [Fact]
    public async Task ModelUnavailable_IsPassedOn()
    {
        var service = Service(new UnavailableClient());

        await Assert.ThrowsAsync<AiUnavailableException>(() => service.GenerateAsync(Purpose, 1000));
    }

    private sealed class UnavailableClient : IBuildSuggestionClient
    {
        public Task<string> SuggestAsync(string prompt, CancellationToken cancellationToken = default) =>
            throw new AiUnavailableException("quota exceeded");
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Api.Tests.Fixtures;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using static AdvancedPCBuilder.Api.Tests.Fixtures.ScriptedSuggestionClient;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// POST /api/ai/generate through the whole system with a scripted fake model (the real Gemini is never called in
/// tests). The checks run on the caller's tenant: its catalog in the prompt, its IDs, its prices.
/// </summary>
public class AiGenerateApiTests : IClassFixture<ApiFactory>
{
    private const string GenerateUrl = "/api/ai/generate";

    private readonly ApiFactory _factory;

    public AiGenerateApiTests(ApiFactory factory)
    {
        _factory = factory;
    }

    /// <summary>A client of an API whose AI model is <paramref name="model"/>, logged in as <paramref name="userName"/>.</summary>
    private async Task<HttpClient> ClientWithModelAsync(IBuildSuggestionClient model, string userName)
    {
        WebApplicationFactory<Program> withModel = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(model)));
        LoginResponse login = await _factory.LoginAsync(userName);   // same signing key, so the token is valid there too

        HttpClient client = withModel.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return client;
    }

    [Fact]
    public async Task NoApiKeyConfigured_Returns503_WithProblemDetails()
    {
        HttpClient client = await _factory.CreateClientForAsync(ApiFactory.TechShopBuilder);

        HttpResponseMessage response = await client.PostAsJsonAsync(GenerateUrl, new GenerateBuildRequest("Office PC", 1000));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(ApiFactory.Json);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem!.Status);
    }

    [Fact]
    public async Task NoToken_Returns401()
    {
        HttpResponseMessage response = await _factory.CreateClient().PostAsJsonAsync(GenerateUrl, new GenerateBuildRequest("Office PC", 1000));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task InvalidInput_Returns400_WithTheFields()
    {
        HttpClient client = await _factory.CreateClientForAsync(ApiFactory.TechShopBuilder);

        HttpResponseMessage response = await client.PostAsJsonAsync(GenerateUrl, new GenerateBuildRequest("", null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(ApiFactory.Json);
        Assert.Equal(["budgetEur", "purpose"], problem!.Errors.Keys.Order());
    }

    [Fact]
    public async Task ValidModelAnswer_Returns200_Accepted_WithTheEnginesReportAndTenantPrices()
    {
        var model = new ScriptedSuggestionClient(Answer(TestRequests.S1, "Quiet office build."));
        HttpClient client = await ClientWithModelAsync(model, ApiFactory.TechShopBuilder);

        HttpResponseMessage response = await client.PostAsJsonAsync(GenerateUrl, new GenerateBuildRequest("Office PC", 1100));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<GenerateBuildResponse>(ApiFactory.Json);
        Assert.Equal(GenerationStatus.Accepted, result!.Status);
        Assert.Equal("ts-cpu-65-am5", result.Build!.CpuId);
        Assert.Equal(CompatibilityStatus.Approved, result.Check!.Status);
        Assert.Equal(414, result.Check.RequiredPsuWatts);
        Assert.Equal(1071, result.Check.TotalPriceEur);   // techshop's seeded prices
        Assert.Equal("Quiet office build.", result.Explanation);
        Assert.Equal(AttemptOutcome.Accepted, Assert.Single(result.Attempts).Outcome);
    }

    [Fact]
    public async Task OnlyBadModelAnswers_Returns200_Failed_WithEveryAttemptsReason()
    {
        // S7 (Rejected), then over budget (S1 = 1071 EUR > 1000), then not JSON.
        var model = new ScriptedSuggestionClient(Answer(TestRequests.S7), Answer(TestRequests.S1), "I cannot help with that.");
        HttpClient client = await ClientWithModelAsync(model, ApiFactory.TechShopBuilder);

        HttpResponseMessage response = await client.PostAsJsonAsync(GenerateUrl, new GenerateBuildRequest("Gaming PC", 1000));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<GenerateBuildResponse>(ApiFactory.Json);
        Assert.Equal(GenerationStatus.Failed, result!.Status);
        Assert.Null(result.Build);
        Assert.Null(result.Check);
        Assert.Equal(
            [AttemptOutcome.Rejected, AttemptOutcome.OverBudget, AttemptOutcome.InvalidFormat],
            result.Attempts.Select(attempt => attempt.Outcome));
        Assert.Equal(3, model.Prompts.Count);   // Ai:MaxAttempts = 3 (appsettings.json)
    }

    [Fact]
    public async Task PcMeistrai_PromptHasOnlyItsOwnCatalog_AndTechShopIdsAreNotAccepted()
    {
        // The model answers with techshop IDs: for pcmeistrai they do not exist.
        string techshopBuild = Answer(TestRequests.S1);
        var model = new ScriptedSuggestionClient(techshopBuild, techshopBuild, techshopBuild);
        HttpClient client = await ClientWithModelAsync(model, ApiFactory.PcMeistraiBuilder);

        HttpResponseMessage response = await client.PostAsJsonAsync(GenerateUrl, new GenerateBuildRequest("Office PC", 5000));

        var result = await response.Content.ReadFromJsonAsync<GenerateBuildResponse>(ApiFactory.Json);
        Assert.Equal(GenerationStatus.Failed, result!.Status);
        Assert.All(result.Attempts, attempt => Assert.Equal(AttemptOutcome.InvalidComponents, attempt.Outcome));
        Assert.Contains("\"id\":\"pm-cpu-65-am5\"", model.Prompts[0]);
        Assert.DoesNotContain("\"id\":\"ts-", model.Prompts[0]);
    }
}

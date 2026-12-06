using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Core.Application;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AdvancedPCBuilder.Api.Endpoints;

/// <summary>POST /api/ai/generate — the AI build generator (any logged-in role; the tenant comes from the token).</summary>
public static class AiEndpoints
{
    public static void MapAiEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/ai").WithTags("AI build generator");
        group.MapPost("/generate", GenerateAsync);
    }

    /// <summary>
    /// 200 Accepted (checked build + report) or 200 Failed (no acceptable answer: a business result, like Rejected);
    /// 400 invalid purpose/budget; 503 the AI model cannot be used (no API key, unreachable, quota, timeout).
    /// </summary>
    private static async Task<Results<Ok<GenerateBuildResponse>, ValidationProblem, ProblemHttpResult>> GenerateAsync(
        GenerateBuildRequest? request, BuildGeneratorService service, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return ApiProblems.Validation(new Dictionary<string, string[]> { ["body"] = ["Request body is required."] });
        }

        ValidationResult<BuildGenerationResult> result;
        try
        {
            result = await service.GenerateAsync(request.Purpose, request.BudgetEur, cancellationToken);
        }
        catch (AiUnavailableException exception)
        {
            return ApiProblems.AiUnavailable(exception.Message);
        }

        if (!result.IsValid)
        {
            return ApiProblems.Validation(result.Errors);
        }

        return TypedResults.Ok(GenerateBuildResponse.From(result.Value!));
    }
}

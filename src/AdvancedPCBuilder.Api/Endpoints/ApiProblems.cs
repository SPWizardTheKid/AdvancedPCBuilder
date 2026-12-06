using Microsoft.AspNetCore.Http.HttpResults;

namespace AdvancedPCBuilder.Api.Endpoints;

/// <summary>The 400 and 404 ProblemDetails responses, built in one place so every endpoint looks the same.</summary>
public static class ApiProblems
{
    /// <summary>
    /// 400 with the errors per field, e.g. { "title": "One or more validation errors occurred.",
    /// "errors": { "cpuId": ["cpuId is required."] } }.
    /// </summary>
    public static ValidationProblem Validation(IReadOnlyDictionary<string, string[]> errors) =>
        TypedResults.ValidationProblem(errors);

    /// <summary>
    /// 404. The response is identical whether the ID does not exist at all or belongs to another
    /// tenant, so a client cannot learn which IDs other tenants have.
    /// </summary>
    public static ProblemHttpResult NotFound(string what, string id) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: $"{what} not found.",
            detail: $"{what} '{id}' was not found.");

    /// <summary>409: the request is valid but clashes with existing data (ID already taken, component still in use).</summary>
    public static ProblemHttpResult Conflict(string detail) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Conflict.",
            detail: detail);

    /// <summary>503: the AI model cannot be used right now; the rest of the system works. The detail says why.</summary>
    public static ProblemHttpResult AiUnavailable(string detail) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "AI build generator unavailable.",
            detail: detail);

    /// <summary>401 for a failed login. The same text for an unknown user and a wrong password.</summary>
    public static ProblemHttpResult LoginFailed() =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Login failed.",
            detail: "Wrong user name or password.");
}

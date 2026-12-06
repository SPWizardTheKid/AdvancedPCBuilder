using System.Security.Claims;
using AdvancedPCBuilder.Api.Auth;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Core.Application;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AdvancedPCBuilder.Api.Endpoints;

/// <summary>/api/auth — login (the only anonymous /api endpoint) and "who am I".</summary>
public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/auth").WithTags("Auth");
        group.MapPost("/login", LoginAsync).AllowAnonymous();
        group.MapGet("/me", Me);
    }

    /// <summary>
    /// 200 with a signed token; 401 for a wrong user name OR password (same answer for both);
    /// 400 when a field is missing.
    /// </summary>
    private static async Task<Results<Ok<LoginResponse>, ValidationProblem, ProblemHttpResult>> LoginAsync(
        LoginRequest? body, AuthService authService, JwtTokenIssuer tokenIssuer, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(body?.UserName))
        {
            errors["userName"] = ["userName is required."];
        }
        if (string.IsNullOrEmpty(body?.Password))
        {
            errors["password"] = ["password is required."];
        }
        if (errors.Count > 0)
        {
            return ApiProblems.Validation(errors);
        }

        AuthenticatedUser? user = await authService.LoginAsync(body!.UserName!, body.Password!, cancellationToken);
        if (user is null)
        {
            return ApiProblems.LoginFailed();
        }

        IssuedToken token = tokenIssuer.Issue(user);
        return TypedResults.Ok(new LoginResponse(token.Token, token.ExpiresAt, user.UserName, user.TenantId, user.Role));
    }

    /// <summary>The claims of the caller's token. Lets a client (and the defence demo) see the tenant and role.</summary>
    private static Ok<CurrentUserResponse> Me(ClaimsPrincipal user) =>
        TypedResults.Ok(new CurrentUserResponse(
            user.FindFirstValue(AuthClaims.UserName) ?? "",
            user.FindFirstValue(AuthClaims.TenantId) ?? "",
            user.FindFirstValue(AuthClaims.Role) ?? ""));
}

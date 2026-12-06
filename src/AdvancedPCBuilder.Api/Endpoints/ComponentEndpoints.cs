using System.Text.Json;
using AdvancedPCBuilder.Api.Auth;
using AdvancedPCBuilder.Api.Contracts;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Components;
using AdvancedPCBuilder.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;

namespace AdvancedPCBuilder.Api.Endpoints;

/// <summary>
/// /api/components — the current tenant's catalog (other tenants' components are invisible).
/// Reading: any logged-in user. Adding, replacing and deleting: Admin only (a Builder gets 403).
/// A component used by a saved build cannot be deleted (409).
/// Another tenant's component ID always gives 404, exactly like an ID that does not exist.
/// </summary>
public static class ComponentEndpoints
{
    private const string Component = "Component";

    public static void MapComponentEndpoints(this IEndpointRouteBuilder api)
    {
        RouteGroupBuilder group = api.MapGroup("/components").WithTags("Components");
        group.MapGet("/", ListAsync);
        group.MapGet("/{id}", GetAsync);
        group.MapPost("/", CreateAsync).RequireAuthorization(AuthPolicies.AdminOnly);
        group.MapPut("/{id}", UpdateAsync).RequireAuthorization(AuthPolicies.AdminOnly);
        group.MapDelete("/{id}", DeleteAsync).RequireAuthorization(AuthPolicies.AdminOnly);
    }

    /// <summary>All components, or one category with ?type=Cpu (also Motherboard, Ram, Gpu, Cooler, Case, Psu, Storage).</summary>
    private static async Task<Results<Ok<List<ComponentResponse>>, ValidationProblem>> ListAsync(
        string? type, IComponentCatalog catalog, CancellationToken cancellationToken)
    {
        ComponentType? componentType = null;
        if (!string.IsNullOrWhiteSpace(type))
        {
            // Enum.IsDefined rejects numbers like "42", which Enum.TryParse would accept.
            if (!Enum.TryParse(type, ignoreCase: true, out ComponentType parsed) || !Enum.IsDefined(parsed))
            {
                string allowed = string.Join(", ", Enum.GetNames<ComponentType>());
                return ApiProblems.Validation(new Dictionary<string, string[]>
                {
                    ["type"] = [$"Unknown component type '{type}'. Allowed: {allowed}."]
                });
            }

            componentType = parsed;
        }

        IReadOnlyList<CatalogComponent> components = await catalog.ListAsync(componentType, cancellationToken);
        return TypedResults.Ok(components.Select(ComponentResponse.From).ToList());
    }

    private static async Task<Results<Ok<ComponentResponse>, ProblemHttpResult>> GetAsync(
        string id, IComponentCatalog catalog, CancellationToken cancellationToken)
    {
        CatalogComponent? component = await catalog.FindAsync(id, cancellationToken);
        if (component is null)
        {
            return ApiProblems.NotFound(Component, id);
        }

        return TypedResults.Ok(ComponentResponse.From(component));
    }

    /// <summary>Admin: adds a component. 201 + Location header; 400 invalid input; 409 the ID already exists.</summary>
    private static async Task<Results<Created<ComponentResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateComponentRequest? body, ComponentCatalogService service, CancellationToken cancellationToken)
    {
        string? specError = ReadSpec(body?.Type, body?.Specs, out ComponentSpec? spec);
        if (specError is not null)
        {
            return SpecsError(specError);
        }

        var input = new ComponentInput(body?.Name, body?.Type, body?.PriceEur, spec);
        CatalogChangeResult result = await service.CreateAsync(body?.Id, input, cancellationToken);
        return result.Status switch
        {
            CatalogChangeStatus.Success => TypedResults.Created(
                $"/api/components/{result.Component!.Id}", ComponentResponse.From(result.Component)),
            CatalogChangeStatus.Invalid => ApiProblems.Validation(result.Errors),
            _ => ApiProblems.Conflict(result.ConflictMessage!)
        };
    }

    /// <summary>Admin: replaces name, type, price and specs. 200; 404 (decided before validation); 400 invalid input.</summary>
    private static async Task<Results<Ok<ComponentResponse>, ValidationProblem, ProblemHttpResult>> UpdateAsync(
        string id, UpdateComponentRequest? body, ComponentCatalogService service, CancellationToken cancellationToken)
    {
        string? specError = ReadSpec(body?.Type, body?.Specs, out ComponentSpec? spec);
        if (specError is not null)
        {
            return SpecsError(specError);
        }

        var input = new ComponentInput(body?.Name, body?.Type, body?.PriceEur, spec);
        CatalogChangeResult result = await service.UpdateAsync(id, input, cancellationToken);
        return result.Status switch
        {
            CatalogChangeStatus.Success => TypedResults.Ok(ComponentResponse.From(result.Component!)),
            CatalogChangeStatus.Invalid => ApiProblems.Validation(result.Errors),
            _ => ApiProblems.NotFound(Component, id)
        };
    }

    /// <summary>Admin: deletes a component. 204; 404; 409 while a saved build of this tenant still uses it.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        string id, ComponentCatalogService service, CancellationToken cancellationToken)
    {
        CatalogChangeResult result = await service.DeleteAsync(id, cancellationToken);
        return result.Status switch
        {
            CatalogChangeStatus.Success => TypedResults.NoContent(),
            CatalogChangeStatus.Conflict => ApiProblems.Conflict(result.ConflictMessage!),
            _ => ApiProblems.NotFound(Component, id)
        };
    }

    /// <summary>
    /// Parsing step: turns the "specs" JSON into the spec record for the given type, with the same
    /// serializer the database uses. A missing type or specs is left to the service (it reports it with
    /// the other field errors); JSON that does not fit the type → 400 right away.
    /// </summary>
    /// <returns>null when there is nothing wrong with the JSON, otherwise the error message for "specs".</returns>
    private static string? ReadSpec(ComponentType? type, JsonElement? specs, out ComponentSpec? spec)
    {
        spec = null;
        if (type is null || !Enum.IsDefined(type.Value) || specs is null || specs.Value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (specs.Value.ValueKind != JsonValueKind.Object)
        {
            return $"specs must be a JSON object for a {type}.";
        }

        try
        {
            spec = ComponentSpecSerializer.Deserialize(type.Value, specs.Value.GetRawText());
            return null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // e.g. "formFactor": "Huge", or a cooler without "kind": "Air"/"Aio".
            return $"specs are not valid for a {type}: {exception.Message}";
        }
    }

    private static ValidationProblem SpecsError(string message) =>
        ApiProblems.Validation(new Dictionary<string, string[]> { ["specs"] = [message] });
}

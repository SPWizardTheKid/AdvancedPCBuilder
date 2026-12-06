using AdvancedPCBuilder.Core.Domain.Components;

namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// Use cases "Admin manages the shop's catalog": add, replace and delete components of the current
/// tenant. Another tenant's component ID behaves exactly like an unknown one (not found); the ports
/// enforce that. A component that a saved build uses cannot be deleted (conflict), so saved builds
/// never point to a missing component. Who may call this (Admin only) is decided by the API.
/// </summary>
public sealed class ComponentCatalogService
{
    public const int MaxIdLength = 50;
    public const int MaxNameLength = 100;
    public const int MaxPriceEur = 100_000;

    private readonly IComponentCatalog _catalog;
    private readonly IBuildRepository _builds;

    public ComponentCatalogService(IComponentCatalog catalog, IBuildRepository builds)
    {
        _catalog = catalog;
        _builds = builds;
    }

    /// <summary>Invalid input → Invalid (all errors at once); a valid but already used ID → Conflict.</summary>
    public async Task<CatalogChangeResult> CreateAsync(
        string? id, ComponentInput input, CancellationToken cancellationToken = default)
    {
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(id))
        {
            errors.Add("id", "id is required.");
        }
        else if (id.Length > MaxIdLength || !id.All(IsIdCharacter))
        {
            errors.Add("id", $"id must be 1–{MaxIdLength} characters: lowercase letters, digits and '-'.");
        }

        ValidateInput(input, errors);
        if (errors.HasErrors)
        {
            return CatalogChangeResult.Invalid(errors.ToDictionary());
        }

        if (await _catalog.FindAsync(id!, cancellationToken) is not null)
        {
            return CatalogChangeResult.Conflict($"Component '{id}' already exists.");
        }

        CatalogComponent component = ToComponent(id!, input);
        await _catalog.AddAsync(component, cancellationToken);
        return CatalogChangeResult.Success(component);
    }

    /// <summary>NotFound is decided before validation, so another tenant's ID is always 404, never 400.</summary>
    public async Task<CatalogChangeResult> UpdateAsync(
        string id, ComponentInput input, CancellationToken cancellationToken = default)
    {
        if (await _catalog.FindAsync(id, cancellationToken) is null)
        {
            return CatalogChangeResult.NotFound();
        }

        var errors = new ValidationErrors();
        ValidateInput(input, errors);
        if (errors.HasErrors)
        {
            return CatalogChangeResult.Invalid(errors.ToDictionary());
        }

        CatalogComponent component = ToComponent(id, input);
        if (!await _catalog.UpdateAsync(component, cancellationToken))
        {
            return CatalogChangeResult.NotFound();
        }

        return CatalogChangeResult.Success(component);
    }

    /// <summary>NotFound first (no hint about other tenants), then Conflict if a saved build still uses it.</summary>
    public async Task<CatalogChangeResult> DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        if (await _catalog.FindAsync(id, cancellationToken) is null)
        {
            return CatalogChangeResult.NotFound();
        }

        // Only this tenant's builds are listed (data layer), so other tenants' builds never block a delete.
        IReadOnlyList<SavedBuild> builds = await _builds.ListAsync(cancellationToken);
        List<string> usedBy = builds
            .Where(build => build.Request.ReferencedIds().Contains(id))
            .Select(build => $"'{build.Name}'")
            .ToList();
        if (usedBy.Count > 0)
        {
            return CatalogChangeResult.Conflict(
                $"Component '{id}' is used by saved build(s) {string.Join(", ", usedBy)}. Change or delete those builds first.");
        }

        if (!await _catalog.DeleteAsync(id, cancellationToken))
        {
            return CatalogChangeResult.NotFound();
        }

        return CatalogChangeResult.Success(null);
    }

    private static void ValidateInput(ComponentInput input, ValidationErrors errors)
    {
        if (string.IsNullOrWhiteSpace(input.Name))
        {
            errors.Add("name", "name is required.");
        }
        else if (input.Name.Trim().Length > MaxNameLength)
        {
            errors.Add("name", $"name must be at most {MaxNameLength} characters.");
        }

        if (input.PriceEur is null)
        {
            errors.Add("priceEur", "priceEur is required.");
        }
        else if (input.PriceEur < 0 || input.PriceEur > MaxPriceEur)
        {
            errors.Add("priceEur", $"priceEur must be between 0 and {MaxPriceEur}.");
        }

        if (input.Type is null || !Enum.IsDefined(input.Type.Value))
        {
            errors.Add("type", "type is required: Cpu, Motherboard, Ram, Gpu, Cooler, Case, Psu or Storage.");
        }
        else
        {
            ComponentSpecValidator.Validate(input.Type.Value, input.Spec, errors);
        }
    }

    /// <summary>Only called after validation, so the ! operators are safe.</summary>
    private static CatalogComponent ToComponent(string id, ComponentInput input) =>
        new(id, input.Name!.Trim(), input.Type!.Value, input.Spec!, input.PriceEur!.Value);

    /// <summary>Lowercase letters, digits and hyphens, like the seeded IDs ("ts-cpu-65-am5").</summary>
    private static bool IsIdCharacter(char c) => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-';
}

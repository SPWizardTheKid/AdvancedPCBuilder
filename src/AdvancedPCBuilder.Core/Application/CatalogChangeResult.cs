namespace AdvancedPCBuilder.Core.Application;

/// <summary>How an Admin catalog change ended. The API maps each to one HTTP status.</summary>
public enum CatalogChangeStatus
{
    /// <summary>Done (201 / 200 / 204).</summary>
    Success,

    /// <summary>Invalid input, see <see cref="CatalogChangeResult.Errors"/> (400).</summary>
    Invalid,

    /// <summary>No such component in the current tenant's catalog (404) — also for another tenant's ID.</summary>
    NotFound,

    /// <summary>Valid request that clashes with existing data: ID taken, or component still used (409).</summary>
    Conflict
}

/// <summary>Result of add / replace / delete of a catalog component.</summary>
public sealed record CatalogChangeResult(
    CatalogChangeStatus Status,
    CatalogComponent? Component,
    IReadOnlyDictionary<string, string[]> Errors,
    string? ConflictMessage)
{
    private static readonly IReadOnlyDictionary<string, string[]> NoErrors = new Dictionary<string, string[]>();

    public static CatalogChangeResult Success(CatalogComponent? component) =>
        new(CatalogChangeStatus.Success, component, NoErrors, null);

    public static CatalogChangeResult Invalid(IReadOnlyDictionary<string, string[]> errors) =>
        new(CatalogChangeStatus.Invalid, null, errors, null);

    public static CatalogChangeResult NotFound() =>
        new(CatalogChangeStatus.NotFound, null, NoErrors, null);

    public static CatalogChangeResult Conflict(string message) =>
        new(CatalogChangeStatus.Conflict, null, NoErrors, message);
}

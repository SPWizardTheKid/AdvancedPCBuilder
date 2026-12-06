using System.Text.Json.Nodes;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Components;
using AdvancedPCBuilder.Infrastructure;

namespace AdvancedPCBuilder.Api.Contracts;

/// <summary>
/// One catalog component as JSON, with this tenant's price. <c>Specs</c> is written by the same
/// serializer the database and the Admin write endpoints use, so a client can send back exactly what it
/// read (e.g. a cooler includes "kind": "Air" / "Aio"). Example: Cpu → { "socket": "AM5", "tdpW": 65 }.
/// </summary>
public sealed record ComponentResponse(string Id, string Name, ComponentType Type, int PriceEur, JsonNode Specs)
{
    public static ComponentResponse From(CatalogComponent component) => new(
        component.Id,
        component.Name,
        component.Type,
        component.PriceEur,
        JsonNode.Parse(ComponentSpecSerializer.Serialize(component.Spec))!);
}

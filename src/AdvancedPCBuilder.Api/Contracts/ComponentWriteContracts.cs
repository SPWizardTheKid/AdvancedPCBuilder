using System.Text.Json;
using AdvancedPCBuilder.Core.Domain.Components;

namespace AdvancedPCBuilder.Api.Contracts;

/// <summary>
/// POST /api/components body (Admin). <c>Specs</c> has the same JSON shape as in GET responses and depends
/// on <c>Type</c>, e.g. Cpu → { "socket": "AM5", "tdpW": 95 }; a Cooler also needs "kind": "Air" or "Aio".
/// All fields are nullable so missing ones become 400 errors.
/// </summary>
public sealed record CreateComponentRequest(string? Id, string? Name, ComponentType? Type, int? PriceEur, JsonElement? Specs);

/// <summary>PUT /api/components/{id} body (Admin): replaces name, type, price and specs. The ID comes from the URL.</summary>
public sealed record UpdateComponentRequest(string? Name, ComponentType? Type, int? PriceEur, JsonElement? Specs);

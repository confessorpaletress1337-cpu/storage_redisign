using System.Text.Json.Serialization;

namespace StorageClient.Redesign.DTOs;

public sealed record AddElementRequest(string Name, int ElementSubtypeId, string? Description,
    IReadOnlyList<ElementPropertyValue> Properties);

public sealed record ElementPropertyValue(int PropertyId, string? StringValue = null, bool? BoolValue = null,
    double? NumericValue = null, string? Unit = null,
    [property: JsonPropertyName("unit_prefix")] string? UnitPrefix = null, bool IsActive = true);

public sealed record SubtypePropertyOption(int Id, string Name, bool? IsBool, bool? IsFinite, bool? IsNumeric, string? Unit);

public sealed record PropertyFiniteValue(string Value);

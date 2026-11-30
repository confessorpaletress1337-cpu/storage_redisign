using System.Text.Json.Serialization;

namespace StorageClient.Redesign.DTOs;

public sealed record UpdateContainerEditableFieldsRequest(
    int CellId, int Count, string? Description, int PackageTypeId, decimal? PackageStep,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Article);

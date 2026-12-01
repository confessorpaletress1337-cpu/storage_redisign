namespace StorageClient.Redesign.DTOs;

public sealed record ElementTypeOption(int? Id, string Name);
public sealed record CellAddressOption(int? Id, string Name);
public sealed record SubtypePropertyLink(string Name, bool IsAssociated)
{
    public string ActionText => IsAssociated ? "Отвязать" : "Привязать";
}

public sealed record CreateSubtypePropertyRequest(string Name, bool? IsBool, bool? IsFinite, bool? IsNumeric, string? Unit);

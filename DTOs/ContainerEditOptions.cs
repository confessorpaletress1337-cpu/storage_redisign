namespace StorageClient.Redesign.DTOs;

public sealed class CellAddressWithCellsDto
{
    public string Name { get; set; } = string.Empty;
    public List<CellDto> Cells { get; set; } = [];
}

public sealed class CellDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed record CellOption(int Id, string Name, string Address)
{
    public string Label => string.IsNullOrWhiteSpace(Address) ? Name : $"{Name} · {Address}";
}

public sealed class PackageTypeDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

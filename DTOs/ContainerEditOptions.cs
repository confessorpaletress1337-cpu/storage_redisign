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
    public int? CellAddressId { get; set; }
    public string? CellAddressName { get; set; }
    public int? CurrentProgress { get; set; }
    public int? ProgressMax { get; set; }
    public string Label => string.IsNullOrWhiteSpace(CellAddressName) ? Name : $"{Name} · {CellAddressName}";
}

public sealed record CellOption(int Id, string Name, string Address, int? CurrentProgress = null, int? ProgressMax = null)
{
    public string Label => string.IsNullOrWhiteSpace(Address) ? Name : $"{Name} · {Address}";
}

public sealed class PackageTypeDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

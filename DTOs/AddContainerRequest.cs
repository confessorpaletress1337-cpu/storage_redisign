namespace StorageClient.Redesign.DTOs;

public sealed record AddContainerRequest(
    int ElementId, int CellId, int Count, int PackageTypeId, decimal? PackageStep,
    int? Article, decimal? Price, DateTime? DateExpired, bool IsDefected, string Description,
    ContainerOperationDocument? Document);

public sealed record ElementOption(int Id, string Name);

public sealed record ElementSubtypeOption(int? Id, string Name, int ElementTypeId = 0);

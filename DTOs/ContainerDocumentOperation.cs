namespace StorageClient.Redesign.DTOs;

public enum ContainerDocumentOperation
{
    Reserve,
    Issue,
    CancelReservation
}

public sealed record ContainerOperationDocument(
    DocumentDto? ExistingDocument, string? FilePath = null, int? TypeId = null, string? Description = null);

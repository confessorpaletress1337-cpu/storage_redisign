using System.Text.Json.Serialization;

namespace StorageClient.Redesign.DTOs;

public enum AdminCatalogKind { Element, Type, Subtype }

public sealed record AdminCatalogItem(int Id, string Name, int ElementTypeId = 0, int ElementSubtypeId = 0,
    string? Description = null);

public sealed record AdminElementProperties(IReadOnlyList<AdminPropertyValue> Properties);

public sealed record AdminPropertyValue(int PropertyId, string Name, string Value, int? ElementId = null,
    string? Unit = null, string? UnitPrefix = null);

public sealed record AdminUserOption(int Id, string Login, string? FirstName, string? LastName, string? Surname,
    string? PhoneWork, string? Email, int OrganizationId, int PositionId);

public sealed record AdminUserLookup(int Id, string Name);

public sealed class AdminUserRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Id { get; init; }
    public required string Login { get; init; }
    public string? Password { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required string Surname { get; init; }
    public required string PhoneWork { get; init; }
    public required string Email { get; init; }
    public int OrganizationId { get; init; }
    public int PositionId { get; init; }
}

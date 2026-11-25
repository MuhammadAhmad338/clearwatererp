namespace ClearwaterERP.Api.DTOs;

public record RoleDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystem,
    IReadOnlyList<string> Permissions,
    int UserCount);

/// <summary>Used for both create and update.</summary>
public record SaveRoleRequest(string Name, string? Description, List<string> Permissions);

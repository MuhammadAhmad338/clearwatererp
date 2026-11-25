namespace ClearwaterERP.Api.DTOs;

public record UserDto(
    Guid Id,
    string FullName,
    string Email,
    bool IsActive,
    Guid RoleId,
    string RoleName,
    DateTime? LastLoginAt,
    DateTime CreatedAt);

public record CreateUserRequest(string FullName, string Email, string Password, Guid RoleId);

public record UpdateUserRequest(string FullName, Guid RoleId, bool IsActive);

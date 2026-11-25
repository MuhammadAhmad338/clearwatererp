namespace ClearwaterERP.Api.DTOs;

/// <summary>Signs up a new company: creates the tenant, its Owner role and the first (owner) user.</summary>
public record RegisterRequest(string CompanyName, string FullName, string Email, string Password);

public record LoginRequest(string Email, string Password);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public record AuthResponse(string AccessToken, DateTime ExpiresAt, MeResponse User);

public record MeResponse(
    Guid UserId,
    string FullName,
    string Email,
    Guid TenantId,
    string CompanyName,
    string Plan,
    string Role,
    IReadOnlyList<string> Permissions);

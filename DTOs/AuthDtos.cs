namespace ClearwaterERP.Api.DTOs;

/// <summary>Signs up a new company: creates the tenant, its Owner role and the first (owner) user.</summary>
public record RegisterRequest(string CompanyName, string FullName, string Email, string Password);

public record LoginRequest(string Email, string Password);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public record AuthResponse(string AccessToken, DateTime ExpiresAt, MeResponse User);

/// <summary>
/// mustChangePassword: true → show the change-password screen; every other call returns 403 until then.
/// subscriptionStatus: Active | Expired (read-only). daysLeft: 0 = last paid day, negative = expired.
/// features: plan-only modules the company has (Expenses, Manufacturing...). Hide menus for the rest.
/// </summary>
public record MeResponse(
    Guid UserId,
    string FullName,
    string Email,
    Guid TenantId,
    string CompanyName,
    string Plan,
    string Role,
    IReadOnlyList<string> Permissions,
    bool MustChangePassword,
    DateOnly PaidUntil,
    string SubscriptionStatus,
    int DaysLeft,
    IReadOnlyList<string> Features);

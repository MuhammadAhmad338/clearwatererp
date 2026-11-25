using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Services.Subscriptions;

namespace ClearwaterERP.Api.DTOs;

public record AdminLoginRequest(string Email, string Password);

public record AdminDto(Guid Id, string FullName, string Email);

public record AdminAuthResponse(string AccessToken, DateTime ExpiresAt, AdminDto Admin);

/// <summary>status: Active | Expired | Deactivated. daysLeft: 0 = last paid day, negative = expired.</summary>
public record AdminTenantDto(
    Guid Id,
    string Name,
    string Plan,
    DateOnly PaidUntil,
    string Status,
    int DaysLeft,
    bool IsActive,
    string? OwnerName,
    string? OwnerEmail,
    int ActiveUsers,
    string? AdminNotes,
    DateTime CreatedAt);

public class AdminTenantQuery : PagedQuery
{
    /// <summary>Company name or owner email.</summary>
    public string? Search { get; set; }
    public SubscriptionStatus? Status { get; set; }
    /// <summary>Only companies whose paid-until date is within this many days (renewal follow-ups).</summary>
    public int? ExpiringWithinDays { get; set; }
}

/// <summary>Leave temporaryPassword empty to generate one. The owner must change it on first login.</summary>
public record CreateTenantRequest(
    string CompanyName,
    string OwnerFullName,
    string OwnerEmail,
    string? TemporaryPassword,
    SubscriptionPlan Plan,
    DateOnly PaidUntil,
    string? AdminNotes);

/// <summary>The temporary password is shown only in this response. Send it to the customer.</summary>
public record CreatedTenantResponse(AdminTenantDto Tenant, string OwnerEmail, string TemporaryPassword);

public record UpdateSubscriptionRequest(SubscriptionPlan Plan, DateOnly PaidUntil, string? AdminNotes);

public record AdminUserDto(
    Guid Id,
    string FullName,
    string Email,
    string Role,
    bool IsActive,
    bool MustChangePassword,
    DateTime? LastLoginAt);

/// <summary>Leave temporaryPassword empty to generate one.</summary>
public record ResetPasswordRequest(string? TemporaryPassword);

public record TemporaryPasswordResponse(string Email, string TemporaryPassword);

/// <summary>Public settings the sign-in page needs before anyone is logged in.</summary>
public record PublicConfigDto(bool RegistrationEnabled, string? SupportWhatsApp, string? SupportEmail);

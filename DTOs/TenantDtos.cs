namespace ClearwaterERP.Api.DTOs;

public record TenantDto(Guid Id, string Name, string Plan, bool IsActive, DateTime CreatedAt);

public record UpdateTenantRequest(string Name);

/// <summary>
/// The company's plan and how much of it is used. status: Active | Expired.
/// daysLeft: 0 = today is the last paid day, negative = expired. isReadOnly: writes are blocked.
/// features: plan-only modules this company has (Expenses, Accounts, Manufacturing...). Hide the rest.
/// </summary>
public record SubscriptionDto(
    string Plan,
    DateOnly PaidUntil,
    string Status,
    int DaysLeft,
    bool IsReadOnly,
    IReadOnlyList<UsageDto> Usage,
    IReadOnlyList<string> Features);

/// <summary>limit null = unlimited.</summary>
public record UsageDto(string Resource, int Used, int? Limit);

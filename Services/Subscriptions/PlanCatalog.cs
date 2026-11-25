using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.Services.Subscriptions;

/// <summary>What each plan allows. null = unlimited. Change the numbers here; nothing else needs editing.</summary>
public sealed record PlanLimits(int? MaxUsers, int? MaxWarehouses, int? MaxProducts);

public static class PlanCatalog
{
    public static PlanLimits For(SubscriptionPlan plan) => plan switch
    {
        SubscriptionPlan.Starter => new PlanLimits(MaxUsers: 3, MaxWarehouses: 1, MaxProducts: 500),
        SubscriptionPlan.Plus => new PlanLimits(MaxUsers: 10, MaxWarehouses: 3, MaxProducts: 5000),
        SubscriptionPlan.Pro => new PlanLimits(MaxUsers: null, MaxWarehouses: null, MaxProducts: null),
        _ => throw new ArgumentOutOfRangeException(nameof(plan)),
    };
}

public enum SubscriptionStatus
{
    /// <summary>Paid up. Full access.</summary>
    Active,
    /// <summary>Paid-until date has passed. Read-only until renewed.</summary>
    Expired,
    /// <summary>Switched off by the platform admin. Nobody can sign in.</summary>
    Deactivated,
}

public static class Subscription
{
    /// <summary>Today's date in UTC. Paid-until dates are compared against this.</summary>
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    public static SubscriptionStatus StatusOf(bool isActive, DateOnly paidUntil) =>
        !isActive ? SubscriptionStatus.Deactivated
        : paidUntil < Today ? SubscriptionStatus.Expired
        : SubscriptionStatus.Active;

    /// <summary>0 = today is the last paid day; negative = expired that many days ago.</summary>
    public static int DaysLeft(DateOnly paidUntil) => paidUntil.DayNumber - Today.DayNumber;
}

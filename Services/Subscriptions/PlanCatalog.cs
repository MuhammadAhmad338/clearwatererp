using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.Services.Subscriptions;

/// <summary>
/// What each plan allows (matches the pricing page). null = unlimited. Change the numbers here; nothing else needs editing.
/// Starter: one user, one godown. Plus and Pro: multiple users and godowns.
/// Plus adds Expenses; Pro adds Accounts and Financial Statements (those modules will check the plan when built).
/// </summary>
public sealed record PlanLimits(int? MaxUsers, int? MaxWarehouses, int? MaxProducts);

/// <summary>Modules sold on some plans only. Gate a controller with [RequiresFeature(PlanFeature.X)].</summary>
public enum PlanFeature
{
    Expenses,
    Accounts,
    FinancialStatements,
    Manufacturing,
    Contracts,
    Payroll,
    Cheques,
}

public static class PlanCatalog
{
    /// <summary>The cheapest plan that includes each feature. Change it here; nothing else needs editing.</summary>
    private static readonly Dictionary<PlanFeature, SubscriptionPlan> MinimumPlan = new()
    {
        [PlanFeature.Expenses] = SubscriptionPlan.Plus,
        [PlanFeature.Accounts] = SubscriptionPlan.Pro,
        [PlanFeature.FinancialStatements] = SubscriptionPlan.Pro,
        // Industry modules (furniture / manufacturing): Pro only.
        [PlanFeature.Manufacturing] = SubscriptionPlan.Pro,
        [PlanFeature.Contracts] = SubscriptionPlan.Pro,
        [PlanFeature.Payroll] = SubscriptionPlan.Pro,
        [PlanFeature.Cheques] = SubscriptionPlan.Pro,
    };

    public static bool Includes(SubscriptionPlan plan, PlanFeature feature) => plan >= MinimumPlan[feature];

    public static SubscriptionPlan MinimumPlanFor(PlanFeature feature) => MinimumPlan[feature];

    public static IReadOnlyList<string> FeaturesOf(SubscriptionPlan plan) =>
        Enum.GetValues<PlanFeature>().Where(f => Includes(plan, f)).Select(f => f.ToString()).ToList();

    public static PlanLimits For(SubscriptionPlan plan) => plan switch
    {
        SubscriptionPlan.Starter => new PlanLimits(MaxUsers: 1, MaxWarehouses: 1, MaxProducts: null),
        SubscriptionPlan.Plus => new PlanLimits(MaxUsers: null, MaxWarehouses: null, MaxProducts: null),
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

namespace ClearwaterERP.Api.Entities;

/// <summary>A subscribing company. Every tenant-owned row points back here.</summary>
public class Tenant : BaseEntity
{
    public required string Name { get; set; }
    public SubscriptionPlan Plan { get; set; } = SubscriptionPlan.Starter;

    /// <summary>Switched off by the platform admin. Nobody in the company can sign in.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Last day that is paid for (inclusive, UTC). After it the company is read-only.</summary>
    public DateOnly PaidUntil { get; set; }

    /// <summary>Private notes for the platform admin (payment reference, WhatsApp number, ...). Never shown to the company.</summary>
    public string? AdminNotes { get; set; }
}

public enum SubscriptionPlan
{
    Starter,
    Plus,
    Pro
}

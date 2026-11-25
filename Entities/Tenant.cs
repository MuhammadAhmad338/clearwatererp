namespace ClearwaterERP.Api.Entities;

/// <summary>A subscribing company. Every tenant-owned row points back here.</summary>
public class Tenant : BaseEntity
{
    public required string Name { get; set; }
    public SubscriptionPlan Plan { get; set; } = SubscriptionPlan.Starter;
    public bool IsActive { get; set; } = true;
}

public enum SubscriptionPlan
{
    Starter,
    Plus,
    Pro
}

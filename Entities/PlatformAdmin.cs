namespace ClearwaterERP.Api.Entities;

/// <summary>
/// The software owner's own login. Not tied to any company: it creates companies,
/// manages their subscriptions and can switch them off. Cannot see company data.
/// </summary>
public class PlatformAdmin : BaseEntity
{
    public required string FullName { get; set; }

    /// <summary>Stored lower-case and unique.</summary>
    public required string Email { get; set; }

    public required string PasswordHash { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAt { get; set; }
}

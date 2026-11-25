namespace ClearwaterERP.Api.Entities;

public class User : TenantEntity
{
    public required string FullName { get; set; }

    /// <summary>Stored lower-case and unique across all tenants, so login needs only email + password.</summary>
    public required string Email { get; set; }

    public required string PasswordHash { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAt { get; set; }

    /// <summary>
    /// Set when someone else chose the password (the platform admin creating the company or
    /// resetting a password). Until it is changed, the user can only call change-password.
    /// </summary>
    public bool MustChangePassword { get; set; }

    public Guid RoleId { get; set; }
    public Role Role { get; set; } = null!;
}

namespace ClearwaterERP.Api.Entities;

public class Role : TenantEntity
{
    public required string Name { get; set; }
    public string? Description { get; set; }

    /// <summary>
    /// System roles (the "Owner" role created at sign-up) can't be edited or deleted
    /// and always get every permission, including ones added in later releases.
    /// </summary>
    public bool IsSystem { get; set; }

    /// <summary>Permission keys from <see cref="Authorization.Permissions"/>. Stored as a Postgres text[].</summary>
    public List<string> Permissions { get; set; } = [];

    public List<User> Users { get; set; } = [];
}

namespace ClearwaterERP.Api.Entities;

/// <summary>Common columns for every table.</summary>
public abstract class BaseEntity
{
    // Version 7 GUIDs are time-ordered, so they index well in Postgres.
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>
/// Marks a row as belonging to one company (tenant). AppDbContext automatically
/// filters these rows to the signed-in user's tenant and stamps TenantId on insert.
/// </summary>
public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

/// <summary>Base class for anything a company owns: products, invoices, users, ...</summary>
public abstract class TenantEntity : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }
}

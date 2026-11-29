using ClearwaterERP.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClearwaterERP.Api.Data.Configurations;

/// <summary>Shared column precisions so every module stores numbers the same way.</summary>
internal static class Precision
{
    public static PropertyBuilder<decimal> AsQuantity(this PropertyBuilder<decimal> p) => p.HasPrecision(18, 3);
    public static PropertyBuilder<decimal> AsMoney(this PropertyBuilder<decimal> p) => p.HasPrecision(18, 2);
    public static PropertyBuilder<decimal?> AsUnitCost(this PropertyBuilder<decimal?> p) => p.HasPrecision(18, 4);
    public static PropertyBuilder<decimal> AsUnitCost(this PropertyBuilder<decimal> p) => p.HasPrecision(18, 4);
    public static PropertyBuilder<decimal> AsPercent(this PropertyBuilder<decimal> p) => p.HasPrecision(5, 2);
}

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.Property(c => c.Name).HasMaxLength(100);
        builder.Property(c => c.Description).HasMaxLength(500);
        builder.HasIndex(c => new { c.TenantId, c.Name }).IsUnique();
    }
}

public class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> builder)
    {
        builder.Property(u => u.Name).HasMaxLength(50);
        builder.Property(u => u.Symbol).HasMaxLength(10);
        builder.HasIndex(u => new { u.TenantId, u.Name }).IsUnique();
    }
}

public class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.Property(w => w.Code).HasMaxLength(20);
        builder.Property(w => w.Name).HasMaxLength(100);
        builder.Property(w => w.Address).HasMaxLength(500);
        builder.HasIndex(w => new { w.TenantId, w.Code }).IsUnique();
        // At most one default warehouse per company, enforced by the database.
        // (Named, so EF keeps it separate from the plain tenant_id index every table gets.)
        builder.HasIndex(w => w.TenantId, "ix_warehouses_one_default_per_tenant")
            .HasDatabaseName("ix_warehouses_one_default_per_tenant")
            .IsUnique().HasFilter("is_default");
    }
}

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.Property(p => p.Sku).HasMaxLength(50);
        builder.Property(p => p.Barcode).HasMaxLength(50);
        builder.Property(p => p.Name).HasMaxLength(200);
        builder.Property(p => p.Description).HasMaxLength(2000);
        builder.Property(p => p.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.CostPrice).AsMoney();
        builder.Property(p => p.SalePrice).AsMoney();
        builder.Property(p => p.ReorderLevel).AsQuantity();

        builder.HasIndex(p => new { p.TenantId, p.Sku }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.Barcode }).IsUnique().HasFilter("barcode IS NOT NULL");
        builder.HasIndex(p => new { p.TenantId, p.Name });
        builder.HasIndex(p => new { p.TenantId, p.Kind });

        builder.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(p => p.Unit).WithMany().HasForeignKey(p => p.UnitId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public void Configure(EntityTypeBuilder<StockLevel> builder)
    {
        builder.Property(s => s.Quantity).AsQuantity();

        // StockService's raw SQL upsert relies on this exact unique index (ON CONFLICT).
        builder.HasIndex(s => new { s.TenantId, s.ProductId, s.WarehouseId }).IsUnique();

        // Last line of defence: stock can never go negative, even through a bug elsewhere.
        builder.ToTable(t => t.HasCheckConstraint("ck_stock_levels_quantity_non_negative", "quantity >= 0"));

        builder.HasOne(s => s.Product).WithMany(p => p.StockLevels).HasForeignKey(s => s.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(s => s.Warehouse).WithMany().HasForeignKey(s => s.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.Property(m => m.Type).HasConversion<string>().HasMaxLength(30);
        builder.Property(m => m.Quantity).AsQuantity();
        builder.Property(m => m.BalanceAfter).AsQuantity();
        builder.Property(m => m.UnitCost).AsUnitCost();
        builder.Property(m => m.ReferenceType).HasMaxLength(50);
        builder.Property(m => m.Note).HasMaxLength(500);

        builder.HasIndex(m => new { m.TenantId, m.ProductId, m.CreatedAt });
        builder.HasIndex(m => new { m.TenantId, m.WarehouseId, m.CreatedAt });
        builder.HasIndex(m => new { m.TenantId, m.ReferenceType, m.ReferenceId });

        builder.HasOne(m => m.Product).WithMany().HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(m => m.Warehouse).WithMany().HasForeignKey(m => m.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

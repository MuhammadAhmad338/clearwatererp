using ClearwaterERP.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClearwaterERP.Api.Data.Configurations;

public class BillOfMaterialsConfiguration : IEntityTypeConfiguration<BillOfMaterials>
{
    public void Configure(EntityTypeBuilder<BillOfMaterials> builder)
    {
        builder.ToTable("bills_of_materials", t =>
        {
            t.HasCheckConstraint("ck_bills_of_materials_output", "output_quantity > 0");
            t.HasCheckConstraint("ck_bills_of_materials_costs", "labour_cost_per_unit >= 0 AND overhead_cost_per_unit >= 0");
        });
        builder.Property(b => b.Code).HasMaxLength(30);
        builder.Property(b => b.Name).HasMaxLength(200);
        builder.Property(b => b.Notes).HasMaxLength(2000);
        builder.Property(b => b.OutputQuantity).AsQuantity();
        builder.Property(b => b.LabourCostPerUnit).AsMoney();
        builder.Property(b => b.OverheadCostPerUnit).AsMoney();
        builder.HasIndex(b => new { b.TenantId, b.Code }).IsUnique();
        builder.HasIndex(b => new { b.TenantId, b.ProductId });
        // At most one default BOM per product.
        builder.HasIndex(b => new { b.TenantId, b.ProductId }, "ix_bills_of_materials_one_default").IsUnique().HasFilter("is_default")
            .HasDatabaseName("ix_bills_of_materials_one_default");
        builder.HasOne(b => b.Product).WithMany().HasForeignKey(b => b.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(b => b.Lines).WithOne().HasForeignKey(l => l.BillOfMaterialsId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class BillOfMaterialsLineConfiguration : IEntityTypeConfiguration<BillOfMaterialsLine>
{
    public void Configure(EntityTypeBuilder<BillOfMaterialsLine> builder)
    {
        builder.ToTable("bill_of_materials_lines", t =>
        {
            t.HasCheckConstraint("ck_bill_of_materials_lines_quantity", "quantity > 0");
            t.HasCheckConstraint("ck_bill_of_materials_lines_wastage", "wastage_percent BETWEEN 0 AND 100");
        });
        builder.Property(l => l.Quantity).HasPrecision(18, 4);
        builder.Property(l => l.WastagePercent).AsPercent();
        builder.Property(l => l.Notes).HasMaxLength(500);
        builder.HasOne(l => l.Component).WithMany().HasForeignKey(l => l.ComponentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ProductionOrderConfiguration : IEntityTypeConfiguration<ProductionOrder>
{
    public void Configure(EntityTypeBuilder<ProductionOrder> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_production_orders_quantity", "planned_quantity > 0 AND produced_quantity >= 0"));
        builder.Property(o => o.Number).HasMaxLength(30);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Notes).HasMaxLength(2000);
        builder.Property(o => o.PlannedQuantity).AsQuantity();
        builder.Property(o => o.ProducedQuantity).AsQuantity();
        builder.Property(o => o.LabourCostPerUnit).AsMoney();
        builder.Property(o => o.OverheadCostPerUnit).AsMoney();
        builder.Property(o => o.OutputValue).AsMoney();
        builder.HasIndex(o => new { o.TenantId, o.Number }).IsUnique();
        builder.HasIndex(o => new { o.TenantId, o.Status, o.StartDate });
        builder.HasIndex(o => new { o.TenantId, o.SalesOrderId });
        builder.HasOne(o => o.Product).WithMany().HasForeignKey(o => o.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(o => o.BillOfMaterials).WithMany().HasForeignKey(o => o.BillOfMaterialsId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(o => o.SalesOrder).WithMany().HasForeignKey(o => o.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(o => o.RawMaterialWarehouse).WithMany().HasForeignKey(o => o.RawMaterialWarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(o => o.WipWarehouse).WithMany().HasForeignKey(o => o.WipWarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(o => o.FinishedGoodsWarehouse).WithMany().HasForeignKey(o => o.FinishedGoodsWarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.ProductionOrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ProductionOrderLineConfiguration : IEntityTypeConfiguration<ProductionOrderLine>
{
    public void Configure(EntityTypeBuilder<ProductionOrderLine> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_production_order_lines_quantities",
            "quantity_per_unit > 0 AND issued_quantity >= 0 AND returned_quantity >= 0 AND consumed_quantity >= 0 AND written_off_quantity >= 0 " +
            "AND returned_quantity + consumed_quantity + written_off_quantity <= issued_quantity"));
        builder.Property(l => l.QuantityPerUnit).HasPrecision(18, 6);
        builder.Property(l => l.WastagePercent).AsPercent();
        builder.Property(l => l.IssuedQuantity).AsQuantity();
        builder.Property(l => l.ReturnedQuantity).AsQuantity();
        builder.Property(l => l.ConsumedQuantity).AsQuantity();
        builder.Property(l => l.WrittenOffQuantity).AsQuantity();
        builder.Property(l => l.IssuedValue).AsMoney();
        builder.Property(l => l.ReturnedValue).AsMoney();
        builder.Property(l => l.ConsumedValue).AsMoney();
        builder.Property(l => l.WrittenOffValue).AsMoney();
        builder.HasOne(l => l.Component).WithMany().HasForeignKey(l => l.ComponentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ProductionEntryConfiguration : IEntityTypeConfiguration<ProductionEntry>
{
    public void Configure(EntityTypeBuilder<ProductionEntry> builder)
    {
        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Note).HasMaxLength(500);
        builder.Property(e => e.OutputQuantity).AsQuantity();
        builder.Property(e => e.Value).AsMoney();
        builder.HasIndex(e => new { e.TenantId, e.ProductionOrderId, e.EntryDate });
        builder.HasOne<ProductionOrder>().WithMany().HasForeignKey(e => e.ProductionOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.Lines).WithOne().HasForeignKey(l => l.ProductionEntryId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ProductionEntryLineConfiguration : IEntityTypeConfiguration<ProductionEntryLine>
{
    public void Configure(EntityTypeBuilder<ProductionEntryLine> builder)
    {
        builder.Property(l => l.Quantity).AsQuantity();
        builder.Property(l => l.Value).AsMoney();
        builder.HasOne(l => l.Component).WithMany().HasForeignKey(l => l.ComponentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductionOrderLine>().WithMany().HasForeignKey(l => l.ProductionOrderLineId).OnDelete(DeleteBehavior.Restrict);
    }
}

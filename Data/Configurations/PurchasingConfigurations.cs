using ClearwaterERP.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClearwaterERP.Api.Data.Configurations;

public class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.Property(o => o.Number).HasMaxLength(30);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Notes).HasMaxLength(2000);
        builder.Property(o => o.SubTotal).AsMoney();
        builder.Property(o => o.DiscountTotal).AsMoney();
        builder.Property(o => o.TaxTotal).AsMoney();
        builder.Property(o => o.Total).AsMoney();
        builder.HasIndex(o => new { o.TenantId, o.Number }).IsUnique();
        builder.HasIndex(o => new { o.TenantId, o.SupplierId, o.OrderDate });
        builder.HasOne(o => o.Supplier).WithMany().HasForeignKey(o => o.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(o => o.Warehouse).WithMany().HasForeignKey(o => o.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.Property(l => l.Quantity).AsQuantity();
        builder.Property(l => l.ReceivedQuantity).AsQuantity();
        builder.Property(l => l.UnitCost).AsUnitCost();
        builder.Property(l => l.DiscountPercent).AsPercent();
        builder.Property(l => l.TaxPercent).AsPercent();
        builder.Property(l => l.LineTotal).AsMoney();
        builder.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_purchase_order_lines_quantity", "quantity > 0 AND received_quantity >= 0");
            t.HasCheckConstraint("ck_purchase_order_lines_percents", "discount_percent BETWEEN 0 AND 100 AND tax_percent BETWEEN 0 AND 100");
        });
    }
}

public class PurchaseBillConfiguration : IEntityTypeConfiguration<PurchaseBill>
{
    public void Configure(EntityTypeBuilder<PurchaseBill> builder)
    {
        builder.Property(b => b.Number).HasMaxLength(30);
        builder.Property(b => b.SupplierInvoiceNumber).HasMaxLength(50);
        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(b => b.Notes).HasMaxLength(2000);
        builder.Property(b => b.VoidReason).HasMaxLength(500);
        builder.Property(b => b.SubTotal).AsMoney();
        builder.Property(b => b.DiscountTotal).AsMoney();
        builder.Property(b => b.TaxTotal).AsMoney();
        builder.Property(b => b.Total).AsMoney();
        builder.HasIndex(b => new { b.TenantId, b.Number }).IsUnique().HasFilter("number IS NOT NULL");
        builder.HasIndex(b => new { b.TenantId, b.SupplierId, b.BillDate });
        builder.HasIndex(b => new { b.TenantId, b.Status, b.BillDate });
        builder.HasOne(b => b.Supplier).WithMany().HasForeignKey(b => b.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(b => b.Warehouse).WithMany().HasForeignKey(b => b.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(b => b.PurchaseOrder).WithMany().HasForeignKey(b => b.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(b => b.Lines).WithOne().HasForeignKey(l => l.PurchaseBillId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class PurchaseBillLineConfiguration : IEntityTypeConfiguration<PurchaseBillLine>
{
    public void Configure(EntityTypeBuilder<PurchaseBillLine> builder)
    {
        builder.Property(l => l.Quantity).AsQuantity();
        builder.Property(l => l.ReturnedQuantity).AsQuantity();
        builder.Property(l => l.UnitCost).AsUnitCost();
        builder.Property(l => l.DiscountPercent).AsPercent();
        builder.Property(l => l.TaxPercent).AsPercent();
        builder.Property(l => l.NetAmount).AsMoney();
        builder.Property(l => l.TaxAmount).AsMoney();
        builder.Property(l => l.LineTotal).AsMoney();
        builder.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(l => l.PurchaseOrderLineId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_purchase_bill_lines_quantity", "quantity > 0 AND returned_quantity >= 0 AND returned_quantity <= quantity");
            t.HasCheckConstraint("ck_purchase_bill_lines_percents", "discount_percent BETWEEN 0 AND 100 AND tax_percent BETWEEN 0 AND 100");
        });
    }
}

public class PurchaseReturnConfiguration : IEntityTypeConfiguration<PurchaseReturn>
{
    public void Configure(EntityTypeBuilder<PurchaseReturn> builder)
    {
        builder.Property(r => r.Number).HasMaxLength(30);
        builder.Property(r => r.Reason).HasMaxLength(500);
        builder.Property(r => r.SubTotal).AsMoney();
        builder.Property(r => r.TaxTotal).AsMoney();
        builder.Property(r => r.Total).AsMoney();
        builder.HasIndex(r => new { r.TenantId, r.Number }).IsUnique();
        builder.HasIndex(r => new { r.TenantId, r.SupplierId, r.ReturnDate });
        builder.HasOne(r => r.PurchaseBill).WithMany().HasForeignKey(r => r.PurchaseBillId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.Supplier).WithMany().HasForeignKey(r => r.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(r => r.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.PurchaseReturnId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class PurchaseReturnLineConfiguration : IEntityTypeConfiguration<PurchaseReturnLine>
{
    public void Configure(EntityTypeBuilder<PurchaseReturnLine> builder)
    {
        builder.Property(l => l.Quantity).AsQuantity();
        builder.Property(l => l.NetAmount).AsMoney();
        builder.Property(l => l.TaxAmount).AsMoney();
        builder.Property(l => l.LineTotal).AsMoney();
        builder.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseBillLine>().WithMany().HasForeignKey(l => l.PurchaseBillLineId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t => t.HasCheckConstraint("ck_purchase_return_lines_quantity", "quantity > 0"));
    }
}

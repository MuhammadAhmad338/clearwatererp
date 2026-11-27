using ClearwaterERP.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClearwaterERP.Api.Data.Configurations;

public class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.Property(o => o.Number).HasMaxLength(30);
        builder.Property(o => o.CustomerReference).HasMaxLength(100);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Notes).HasMaxLength(2000);
        builder.Property(o => o.WithholdingTaxPercent).AsPercent();
        builder.Property(o => o.RetentionPercent).AsPercent();
        builder.Property(o => o.SubTotal).AsMoney();
        builder.Property(o => o.DiscountTotal).AsMoney();
        builder.Property(o => o.TaxTotal).AsMoney();
        builder.Property(o => o.Total).AsMoney();
        builder.HasIndex(o => new { o.TenantId, o.Number }).IsUnique();
        builder.HasIndex(o => new { o.TenantId, o.CustomerId, o.OrderDate });
        builder.HasOne(o => o.Customer).WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(o => o.Warehouse).WithMany().HasForeignKey(o => o.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.SalesOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(t => t.HasCheckConstraint("ck_sales_orders_percents",
            "withholding_tax_percent BETWEEN 0 AND 100 AND retention_percent BETWEEN 0 AND 100"));
    }
}

public class SalesOrderLineConfiguration : IEntityTypeConfiguration<SalesOrderLine>
{
    public void Configure(EntityTypeBuilder<SalesOrderLine> builder)
    {
        builder.Property(l => l.Quantity).AsQuantity();
        builder.Property(l => l.DeliveredQuantity).AsQuantity();
        builder.Property(l => l.InvoicedQuantity).AsQuantity();
        builder.Property(l => l.UnitPrice).AsUnitCost();
        builder.Property(l => l.DiscountPercent).AsPercent();
        builder.Property(l => l.TaxPercent).AsPercent();
        builder.Property(l => l.LineTotal).AsMoney();
        builder.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_sales_order_lines_quantity", "quantity > 0 AND delivered_quantity >= 0 AND invoiced_quantity >= 0");
            t.HasCheckConstraint("ck_sales_order_lines_percents", "discount_percent BETWEEN 0 AND 100 AND tax_percent BETWEEN 0 AND 100");
        });
    }
}

public class DeliveryChallanConfiguration : IEntityTypeConfiguration<DeliveryChallan>
{
    public void Configure(EntityTypeBuilder<DeliveryChallan> builder)
    {
        builder.Property(c => c.Number).HasMaxLength(30);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.VehicleNumber).HasMaxLength(30);
        builder.Property(c => c.DriverName).HasMaxLength(100);
        builder.Property(c => c.DeliveryAddress).HasMaxLength(500);
        builder.Property(c => c.Notes).HasMaxLength(2000);
        builder.Property(c => c.VoidReason).HasMaxLength(500);
        builder.HasIndex(c => new { c.TenantId, c.Number }).IsUnique().HasFilter("number IS NOT NULL");
        builder.HasIndex(c => new { c.TenantId, c.CustomerId, c.ChallanDate });
        builder.HasIndex(c => new { c.TenantId, c.SalesOrderId });
        builder.HasOne(c => c.Customer).WithMany().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(c => c.Warehouse).WithMany().HasForeignKey(c => c.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(c => c.SalesOrder).WithMany().HasForeignKey(c => c.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(c => c.Lines).WithOne().HasForeignKey(l => l.DeliveryChallanId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class DeliveryChallanLineConfiguration : IEntityTypeConfiguration<DeliveryChallanLine>
{
    public void Configure(EntityTypeBuilder<DeliveryChallanLine> builder)
    {
        builder.Property(l => l.Quantity).AsQuantity();
        builder.Property(l => l.InvoicedQuantity).AsQuantity();
        builder.Property(l => l.UnitCost).AsUnitCost();
        builder.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesOrderLine>().WithMany().HasForeignKey(l => l.SalesOrderLineId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t => t.HasCheckConstraint("ck_delivery_challan_lines_quantity",
            "quantity > 0 AND invoiced_quantity >= 0 AND invoiced_quantity <= quantity"));
    }
}

public class SalesInvoiceConfiguration : IEntityTypeConfiguration<SalesInvoice>
{
    public void Configure(EntityTypeBuilder<SalesInvoice> builder)
    {
        builder.Property(i => i.Number).HasMaxLength(30);
        builder.Property(i => i.CustomerReference).HasMaxLength(100);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.Notes).HasMaxLength(2000);
        builder.Property(i => i.VoidReason).HasMaxLength(500);
        builder.Property(i => i.SubTotal).AsMoney();
        builder.Property(i => i.DiscountTotal).AsMoney();
        builder.Property(i => i.TaxTotal).AsMoney();
        builder.Property(i => i.Total).AsMoney();
        builder.Property(i => i.WithholdingTaxPercent).AsPercent();
        builder.Property(i => i.WithholdingTaxAmount).AsMoney();
        builder.Property(i => i.RetentionPercent).AsPercent();
        builder.Property(i => i.RetentionAmount).AsMoney();
        builder.Property(i => i.CostTotal).AsMoney();
        builder.HasIndex(i => new { i.TenantId, i.Number }).IsUnique().HasFilter("number IS NOT NULL");
        builder.HasIndex(i => new { i.TenantId, i.CustomerId, i.InvoiceDate });
        builder.HasIndex(i => new { i.TenantId, i.Status, i.InvoiceDate });
        builder.HasIndex(i => new { i.TenantId, i.SalesOrderId });
        builder.HasOne(i => i.Customer).WithMany().HasForeignKey(i => i.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(i => i.Warehouse).WithMany().HasForeignKey(i => i.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(i => i.SalesOrder).WithMany().HasForeignKey(i => i.SalesOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(i => i.Lines).WithOne().HasForeignKey(l => l.SalesInvoiceId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(t => t.HasCheckConstraint("ck_sales_invoices_percents",
            "withholding_tax_percent BETWEEN 0 AND 100 AND retention_percent BETWEEN 0 AND 100"));
    }
}

public class SalesInvoiceLineConfiguration : IEntityTypeConfiguration<SalesInvoiceLine>
{
    public void Configure(EntityTypeBuilder<SalesInvoiceLine> builder)
    {
        builder.Property(l => l.Quantity).AsQuantity();
        builder.Property(l => l.ReturnedQuantity).AsQuantity();
        builder.Property(l => l.UnitPrice).AsUnitCost();
        builder.Property(l => l.DiscountPercent).AsPercent();
        builder.Property(l => l.TaxPercent).AsPercent();
        builder.Property(l => l.NetAmount).AsMoney();
        builder.Property(l => l.TaxAmount).AsMoney();
        builder.Property(l => l.LineTotal).AsMoney();
        builder.Property(l => l.UnitCost).AsUnitCost();
        builder.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeliveryChallanLine>().WithMany().HasForeignKey(l => l.DeliveryChallanLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesOrderLine>().WithMany().HasForeignKey(l => l.SalesOrderLineId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_sales_invoice_lines_quantity", "quantity > 0 AND returned_quantity >= 0 AND returned_quantity <= quantity");
            t.HasCheckConstraint("ck_sales_invoice_lines_percents", "discount_percent BETWEEN 0 AND 100 AND tax_percent BETWEEN 0 AND 100");
        });
    }
}

public class SalesReturnConfiguration : IEntityTypeConfiguration<SalesReturn>
{
    public void Configure(EntityTypeBuilder<SalesReturn> builder)
    {
        builder.Property(r => r.Number).HasMaxLength(30);
        builder.Property(r => r.Reason).HasMaxLength(500);
        builder.Property(r => r.SubTotal).AsMoney();
        builder.Property(r => r.TaxTotal).AsMoney();
        builder.Property(r => r.Total).AsMoney();
        builder.Property(r => r.WithholdingTaxAmount).AsMoney();
        builder.Property(r => r.RetentionAmount).AsMoney();
        builder.Property(r => r.CostTotal).AsMoney();
        builder.HasIndex(r => new { r.TenantId, r.Number }).IsUnique();
        builder.HasIndex(r => new { r.TenantId, r.CustomerId, r.ReturnDate });
        builder.HasOne(r => r.SalesInvoice).WithMany().HasForeignKey(r => r.SalesInvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.Customer).WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.Warehouse).WithMany().HasForeignKey(r => r.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.SalesReturnId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class SalesReturnLineConfiguration : IEntityTypeConfiguration<SalesReturnLine>
{
    public void Configure(EntityTypeBuilder<SalesReturnLine> builder)
    {
        builder.Property(l => l.Quantity).AsQuantity();
        builder.Property(l => l.NetAmount).AsMoney();
        builder.Property(l => l.TaxAmount).AsMoney();
        builder.Property(l => l.LineTotal).AsMoney();
        builder.Property(l => l.UnitCost).AsUnitCost();
        builder.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SalesInvoiceLine>().WithMany().HasForeignKey(l => l.SalesInvoiceLineId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t => t.HasCheckConstraint("ck_sales_return_lines_quantity", "quantity > 0"));
    }
}

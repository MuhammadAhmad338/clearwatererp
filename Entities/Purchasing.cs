namespace ClearwaterERP.Api.Entities;

public enum PurchaseOrderStatus
{
    /// <summary>Being prepared; can still be edited.</summary>
    Draft,
    /// <summary>Approved and sent to the supplier; waiting for goods.</summary>
    Open,
    PartiallyReceived,
    Received,
    /// <summary>Partly received and the rest will never come.</summary>
    Closed,
    Cancelled,
}

/// <summary>An order to a supplier. Changes neither stock nor balances; goods arrive through purchase bills.</summary>
public class PurchaseOrder : TenantEntity
{
    public required string Number { get; set; }
    public Guid SupplierId { get; set; }
    public Party Supplier { get; set; } = null!;
    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public DateOnly OrderDate { get; set; }
    public DateOnly? ExpectedDate { get; set; }
    public PurchaseOrderStatus Status { get; set; } = PurchaseOrderStatus.Draft;
    public string? Notes { get; set; }

    public decimal SubTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }

    public Guid? CreatedByUserId { get; set; }
    public List<PurchaseOrderLine> Lines { get; set; } = [];
}

public class PurchaseOrderLine : TenantEntity
{
    public Guid PurchaseOrderId { get; set; }
    public int LineNumber { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public decimal Quantity { get; set; }
    /// <summary>Total received through posted bills. Kept up to date when bills are posted or voided.</summary>
    public decimal ReceivedQuantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal LineTotal { get; set; }
}

public enum PurchaseBillStatus
{
    /// <summary>Saved but not counted anywhere yet; can be edited or deleted.</summary>
    Draft,
    /// <summary>Stock received, supplier balance increased, average cost updated.</summary>
    Posted,
    /// <summary>Cancelled after posting; stock and balance were reversed.</summary>
    Voided,
}

/// <summary>
/// The supplier's invoice for goods received (goods receipt and bill in one).
/// Posting it brings stock in, adds to what we owe the supplier and updates average cost.
/// </summary>
public class PurchaseBill : TenantEntity
{
    /// <summary>BILL-00001. Given when the bill is posted, so deleted drafts leave no gaps.</summary>
    public string? Number { get; set; }
    public Guid SupplierId { get; set; }
    public Party Supplier { get; set; } = null!;
    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public Guid? PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }

    public DateOnly BillDate { get; set; }
    public DateOnly DueDate { get; set; }
    /// <summary>The number printed on the supplier's own invoice.</summary>
    public string? SupplierInvoiceNumber { get; set; }
    public PurchaseBillStatus Status { get; set; } = PurchaseBillStatus.Draft;
    public string? Notes { get; set; }

    public decimal SubTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }

    public DateTime? PostedAt { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public List<PurchaseBillLine> Lines { get; set; } = [];
}

public class PurchaseBillLine : TenantEntity
{
    public Guid PurchaseBillId { get; set; }
    public int LineNumber { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public Guid? PurchaseOrderLineId { get; set; }
    public decimal Quantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal TaxPercent { get; set; }
    /// <summary>Quantity × unit cost − discount, before tax. Divided by quantity it is the cost of one unit in stock.</summary>
    public decimal NetAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
}

/// <summary>Goods sent back to the supplier against a posted bill. Takes stock out and reduces what we owe.</summary>
public class PurchaseReturn : TenantEntity
{
    public required string Number { get; set; }
    public Guid PurchaseBillId { get; set; }
    public PurchaseBill PurchaseBill { get; set; } = null!;
    public Guid SupplierId { get; set; }
    public Party Supplier { get; set; } = null!;
    public Guid WarehouseId { get; set; }
    public DateOnly ReturnDate { get; set; }
    public required string Reason { get; set; }

    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }

    public Guid? CreatedByUserId { get; set; }
    public List<PurchaseReturnLine> Lines { get; set; } = [];
}

public class PurchaseReturnLine : TenantEntity
{
    public Guid PurchaseReturnId { get; set; }
    public Guid PurchaseBillLineId { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal NetAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
}

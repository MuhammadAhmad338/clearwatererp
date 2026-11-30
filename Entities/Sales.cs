namespace ClearwaterERP.Api.Entities;

public enum SalesOrderStatus
{
    /// <summary>Being prepared; can still be edited.</summary>
    Draft,
    /// <summary>Accepted; goods can be delivered and invoiced against it.</summary>
    Confirmed,
    PartiallyDelivered,
    Delivered,
    /// <summary>Partly delivered and the rest will never go.</summary>
    Closed,
    Cancelled,
}

/// <summary>
/// A customer's order, e.g. an Army tender for 100 beds. Changes neither stock nor balances.
/// Goods go out through delivery challans (or invoices that deliver directly); money is billed through invoices.
/// WithholdingTaxPercent and RetentionPercent are copied onto invoices made from the order.
/// </summary>
public class SalesOrder : TenantEntity
{
    public required string Number { get; set; }
    public Guid CustomerId { get; set; }
    public Party Customer { get; set; } = null!;
    /// <summary>The warehouse goods are normally dispatched from (e.g. Finished Goods Godown).</summary>
    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public DateOnly OrderDate { get; set; }
    public DateOnly? DeliveryDate { get; set; }
    /// <summary>The customer's own reference: their PO, tender or contract number.</summary>
    public string? CustomerReference { get; set; }
    public SalesOrderStatus Status { get; set; } = SalesOrderStatus.Draft;
    public string? Notes { get; set; }

    public decimal WithholdingTaxPercent { get; set; }
    public decimal RetentionPercent { get; set; }

    public decimal SubTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }

    public Guid? CreatedByUserId { get; set; }
    public List<SalesOrderLine> Lines { get; set; } = [];
}

public class SalesOrderLine : TenantEntity
{
    public Guid SalesOrderId { get; set; }
    public int LineNumber { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public decimal Quantity { get; set; }
    /// <summary>Sent out through posted challans or invoices that deliver directly.</summary>
    public decimal DeliveredQuantity { get; set; }
    /// <summary>Billed through posted invoices.</summary>
    public decimal InvoicedQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal LineTotal { get; set; }
}

/// <summary>Shared by delivery challans and sales invoices.</summary>
public enum SalesDocumentStatus
{
    /// <summary>Saved but not counted anywhere yet; can be edited or deleted.</summary>
    Draft,
    Posted,
    /// <summary>Cancelled after posting; its effects were reversed.</summary>
    Voided,
}

/// <summary>
/// Delivery challan / gate pass: goods leaving the warehouse. Posting takes the stock out and
/// counts the quantity as delivered on the sales order. It has no prices and doesn't touch the
/// customer's balance; the goods are billed later by an invoice that refers to the challan lines.
/// </summary>
public class DeliveryChallan : TenantEntity
{
    /// <summary>DC-00001. Given when posted, so deleted drafts leave no gaps.</summary>
    public string? Number { get; set; }
    public Guid CustomerId { get; set; }
    public Party Customer { get; set; } = null!;
    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public Guid? SalesOrderId { get; set; }
    public SalesOrder? SalesOrder { get; set; }

    public DateOnly ChallanDate { get; set; }
    public SalesDocumentStatus Status { get; set; } = SalesDocumentStatus.Draft;
    public string? VehicleNumber { get; set; }
    public string? DriverName { get; set; }
    public string? DeliveryAddress { get; set; }
    public string? Notes { get; set; }

    public DateTime? PostedAt { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public List<DeliveryChallanLine> Lines { get; set; } = [];
}

public class DeliveryChallanLine : TenantEntity
{
    public Guid DeliveryChallanId { get; set; }
    public int LineNumber { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public Guid? SalesOrderLineId { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>Billed by posted invoices. A challan line is fully billed when this equals Quantity.</summary>
    public decimal InvoicedQuantity { get; set; }
    /// <summary>Average cost of one unit when it left the warehouse (set on posting). Feeds cost of goods sold.</summary>
    public decimal UnitCost { get; set; }
}

/// <summary>
/// A bill to a customer. Posting adds the total to what the customer owes and records cost of goods sold.
/// Lines that bill a challan don't move stock (it already left); other stock lines take stock out on posting.
///
/// Government and Army contracts:
///   WithholdingTaxAmount = income tax the customer deducts at source (WithholdingTaxPercent of the amount before GST).
///     It is taken off the customer's balance when the invoice is posted, because it will never be paid to us.
///   RetentionAmount = security deposit / retention money held back (RetentionPercent of Total).
///     It stays in the customer's balance but is not due until RetentionDueDate (the end of the contract).
/// </summary>
public class SalesInvoice : TenantEntity
{
    /// <summary>INV-00001. Given when posted, so deleted drafts leave no gaps.</summary>
    public string? Number { get; set; }
    public Guid CustomerId { get; set; }
    public Party Customer { get; set; } = null!;
    /// <summary>Where stock lines not billed from a challan are taken from.</summary>
    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public Guid? SalesOrderId { get; set; }
    public SalesOrder? SalesOrder { get; set; }

    public DateOnly InvoiceDate { get; set; }
    public DateOnly DueDate { get; set; }
    public string? CustomerReference { get; set; }
    public SalesDocumentStatus Status { get; set; } = SalesDocumentStatus.Draft;
    public string? Notes { get; set; }

    public decimal SubTotal { get; set; }
    public decimal DiscountTotal { get; set; }
    /// <summary>GST / sales tax.</summary>
    public decimal TaxTotal { get; set; }
    /// <summary>Net of discount, plus tax. What the invoice is worth.</summary>
    public decimal Total { get; set; }

    public decimal WithholdingTaxPercent { get; set; }
    public decimal WithholdingTaxAmount { get; set; }
    public decimal RetentionPercent { get; set; }
    public decimal RetentionAmount { get; set; }
    public DateOnly? RetentionDueDate { get; set; }

    /// <summary>Cost of the goods sold (quantity × unit cost), for gross profit.</summary>
    public decimal CostTotal { get; set; }

    public DateTime? PostedAt { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public List<SalesInvoiceLine> Lines { get; set; } = [];
}

public class SalesInvoiceLine : TenantEntity
{
    public Guid SalesInvoiceId { get; set; }
    public int LineNumber { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    /// <summary>Set when this line bills goods already sent on a challan. No stock moves for it.</summary>
    public Guid? DeliveryChallanLineId { get; set; }
    /// <summary>The order line this line bills (taken from the challan line when billing a challan).</summary>
    public Guid? SalesOrderLineId { get; set; }
    public decimal Quantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal TaxPercent { get; set; }
    /// <summary>Quantity × unit price − discount, before tax.</summary>
    public decimal NetAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    /// <summary>Cost of one unit sold, set on posting. 0 for services.</summary>
    public decimal UnitCost { get; set; }
}

/// <summary>
/// Goods a customer sent back against a posted invoice. Brings stock back in and reduces what
/// the customer owes. The invoice's withholding tax and retention are reduced pro rata.
/// </summary>
public class SalesReturn : TenantEntity
{
    public required string Number { get; set; }
    public Guid SalesInvoiceId { get; set; }
    public SalesInvoice SalesInvoice { get; set; } = null!;
    public Guid CustomerId { get; set; }
    public Party Customer { get; set; } = null!;
    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    public DateOnly ReturnDate { get; set; }
    public required string Reason { get; set; }

    public decimal SubTotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    /// <summary>The share of the invoice's withholding tax that no longer applies.</summary>
    public decimal WithholdingTaxAmount { get; set; }
    /// <summary>The share of the invoice's retention that no longer applies.</summary>
    public decimal RetentionAmount { get; set; }
    public decimal CostTotal { get; set; }

    public Guid? CreatedByUserId { get; set; }
    public List<SalesReturnLine> Lines { get; set; } = [];
}

public class SalesReturnLine : TenantEntity
{
    public Guid SalesReturnId { get; set; }
    public Guid SalesInvoiceLineId { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal NetAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    public decimal UnitCost { get; set; }
}

using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.DTOs;

// ---------- Requests ----------

/// <summary>
/// One line on a sales order or invoice. discountPercent and taxPercent (GST) are 0–100.
/// On an invoice, set at most one of:
///   deliveryChallanLineId: bills goods already sent on that challan line (no stock moves);
///   salesOrderLineId: delivers and bills against that order line now (stock goes out on posting).
/// Neither = a plain sale (stock products go out on posting).
/// </summary>
public record SalesLineRequest(
    Guid ProductId,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountPercent = 0,
    decimal TaxPercent = 0,
    Guid? SalesOrderLineId = null,
    Guid? DeliveryChallanLineId = null);

/// <summary>
/// orderDate defaults to today. customerReference = their PO / tender / contract number.
/// withholdingTaxPercent and retentionPercent are copied onto invoices made from this order.
/// </summary>
public record SaveSalesOrderRequest(
    Guid CustomerId,
    Guid WarehouseId,
    DateOnly? OrderDate,
    DateOnly? DeliveryDate,
    string? CustomerReference,
    string? Notes,
    List<SalesLineRequest> Lines,
    decimal WithholdingTaxPercent = 0,
    decimal RetentionPercent = 0);

/// <summary>salesOrderLineId: the order line this delivers against (needs salesOrderId on the challan).</summary>
public record ChallanLineRequest(Guid ProductId, decimal Quantity, Guid? SalesOrderLineId = null);

/// <summary>challanDate defaults to today. post: true saves and posts in one step (stock goes out).</summary>
public record SaveDeliveryChallanRequest(
    Guid CustomerId,
    Guid WarehouseId,
    Guid? SalesOrderId,
    DateOnly? ChallanDate,
    string? VehicleNumber,
    string? DriverName,
    string? DeliveryAddress,
    string? Notes,
    List<ChallanLineRequest> Lines,
    bool Post = false);

/// <summary>
/// invoiceDate defaults to today; dueDate defaults to invoiceDate + the customer's payment terms.
/// withholdingTaxPercent: income tax the customer deducts at source, on the amount before GST.
/// retentionPercent: security / retention money held back, on the invoice total; due on retentionDueDate.
/// post: true saves and posts in one step.
/// </summary>
public record SaveSalesInvoiceRequest(
    Guid CustomerId,
    Guid WarehouseId,
    Guid? SalesOrderId,
    DateOnly? InvoiceDate,
    DateOnly? DueDate,
    string? CustomerReference,
    string? Notes,
    List<SalesLineRequest> Lines,
    decimal WithholdingTaxPercent = 0,
    decimal RetentionPercent = 0,
    DateOnly? RetentionDueDate = null,
    bool Post = false);

public record VoidSalesDocumentRequest(string Reason);

public record SalesReturnLineRequest(Guid SalesInvoiceLineId, decimal Quantity);

/// <summary>returnDate defaults to today; warehouseId (where the goods come back) defaults to the invoice's.</summary>
public record CreateSalesReturnRequest(
    Guid SalesInvoiceId,
    Guid? WarehouseId,
    DateOnly? ReturnDate,
    string Reason,
    List<SalesReturnLineRequest> Lines);

public class SalesOrderQuery : PagedQuery
{
    public SalesOrderStatus? Status { get; set; }
    public Guid? CustomerId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    /// <summary>Order number, customer reference or customer name.</summary>
    public string? Search { get; set; }
}

public class DeliveryChallanQuery : PagedQuery
{
    public SalesDocumentStatus? Status { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? SalesOrderId { get; set; }
    /// <summary>true = only posted challans with something not yet invoiced.</summary>
    public bool UninvoicedOnly { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    /// <summary>Challan number, vehicle number or customer name.</summary>
    public string? Search { get; set; }
}

public class SalesInvoiceQuery : PagedQuery
{
    public SalesDocumentStatus? Status { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? SalesOrderId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    /// <summary>Invoice number, customer reference or customer name.</summary>
    public string? Search { get; set; }
}

public class SalesReturnQuery : PagedQuery
{
    public Guid? CustomerId { get; set; }
    public Guid? SalesInvoiceId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

// ---------- Responses ----------

public record SalesOrderSummaryDto(
    Guid Id, string Number, SalesOrderStatus Status,
    Guid CustomerId, string CustomerCode, string CustomerName, string WarehouseName,
    DateOnly OrderDate, DateOnly? DeliveryDate, string? CustomerReference,
    decimal Total, decimal OrderedQuantity, decimal DeliveredQuantity, decimal InvoicedQuantity, DateTime CreatedAt);

public record SalesOrderLineDto(
    Guid Id, int LineNumber, Guid ProductId, string Sku, string ProductName, string Unit,
    decimal Quantity, decimal DeliveredQuantity, decimal InvoicedQuantity,
    decimal PendingDelivery, decimal DeliveredNotInvoiced,
    decimal UnitPrice, decimal DiscountPercent, decimal TaxPercent, decimal LineTotal);

public record SalesOrderDto(
    Guid Id, string Number, SalesOrderStatus Status,
    Guid CustomerId, string CustomerCode, string CustomerName,
    Guid WarehouseId, string WarehouseName,
    DateOnly OrderDate, DateOnly? DeliveryDate, string? CustomerReference, string? Notes,
    decimal WithholdingTaxPercent, decimal RetentionPercent,
    decimal SubTotal, decimal DiscountTotal, decimal TaxTotal, decimal Total,
    string? CreatedBy, DateTime CreatedAt,
    IReadOnlyList<SalesOrderLineDto> Lines);

/// <summary>number is null while the challan is a draft.</summary>
public record DeliveryChallanSummaryDto(
    Guid Id, string? Number, SalesDocumentStatus Status,
    Guid CustomerId, string CustomerCode, string CustomerName, string WarehouseName,
    string? SalesOrderNumber, DateOnly ChallanDate, string? VehicleNumber,
    decimal TotalQuantity, decimal InvoicedQuantity, DateTime CreatedAt);

public record DeliveryChallanLineDto(
    Guid Id, int LineNumber, Guid ProductId, string Sku, string ProductName, string Unit,
    Guid? SalesOrderLineId, decimal Quantity, decimal InvoicedQuantity, decimal UninvoicedQuantity, decimal UnitCost);

public record DeliveryChallanDto(
    Guid Id, string? Number, SalesDocumentStatus Status,
    Guid CustomerId, string CustomerCode, string CustomerName,
    Guid WarehouseId, string WarehouseName,
    Guid? SalesOrderId, string? SalesOrderNumber, string? CustomerReference,
    DateOnly ChallanDate, string? VehicleNumber, string? DriverName, string? DeliveryAddress, string? Notes,
    DateTime? PostedAt, DateTime? VoidedAt, string? VoidReason,
    string? CreatedBy, DateTime CreatedAt,
    IReadOnlyList<DeliveryChallanLineDto> Lines);

/// <summary>
/// number is null while the invoice is a draft.
/// netReceivable = total − withholdingTaxAmount − retentionAmount: what the customer should pay now.
/// </summary>
public record SalesInvoiceSummaryDto(
    Guid Id, string? Number, SalesDocumentStatus Status,
    Guid CustomerId, string CustomerCode, string CustomerName, string WarehouseName,
    string? SalesOrderNumber, DateOnly InvoiceDate, DateOnly DueDate, string? CustomerReference,
    decimal Total, decimal WithholdingTaxAmount, decimal RetentionAmount, decimal NetReceivable, DateTime CreatedAt);

public record SalesInvoiceLineDto(
    Guid Id, int LineNumber, Guid ProductId, string Sku, string ProductName, string Unit, ProductType ProductType,
    Guid? SalesOrderLineId, Guid? DeliveryChallanLineId, string? DeliveryChallanNumber,
    decimal Quantity, decimal ReturnedQuantity,
    decimal UnitPrice, decimal DiscountPercent, decimal TaxPercent,
    decimal NetAmount, decimal TaxAmount, decimal LineTotal, decimal UnitCost);

/// <summary>
/// grossProfit = (total before tax) − costTotal, before returns. Returned* fields sum the returns against this invoice.
/// </summary>
public record SalesInvoiceDto(
    Guid Id, string? Number, SalesDocumentStatus Status,
    Guid CustomerId, string CustomerCode, string CustomerName, string? CustomerTaxNumber,
    Guid WarehouseId, string WarehouseName,
    Guid? SalesOrderId, string? SalesOrderNumber,
    DateOnly InvoiceDate, DateOnly DueDate, string? CustomerReference, string? Notes,
    decimal SubTotal, decimal DiscountTotal, decimal TaxTotal, decimal Total,
    decimal WithholdingTaxPercent, decimal WithholdingTaxAmount,
    decimal RetentionPercent, decimal RetentionAmount, DateOnly? RetentionDueDate,
    decimal NetReceivable, decimal CostTotal, decimal GrossProfit,
    decimal ReturnedTotal, decimal ReturnedWithholdingTax, decimal ReturnedRetention,
    DateTime? PostedAt, DateTime? VoidedAt, string? VoidReason,
    string? CreatedBy, DateTime CreatedAt,
    IReadOnlyList<SalesInvoiceLineDto> Lines);

public record SalesReturnLineDto(
    Guid Id, Guid SalesInvoiceLineId, Guid ProductId, string Sku, string ProductName,
    decimal Quantity, decimal NetAmount, decimal TaxAmount, decimal LineTotal);

/// <summary>creditedToCustomer = total − withholdingTaxAmount: how much the customer's balance went down.</summary>
public record SalesReturnDto(
    Guid Id, string Number, Guid SalesInvoiceId, string? InvoiceNumber,
    Guid CustomerId, string CustomerCode, string CustomerName, Guid WarehouseId, string WarehouseName,
    DateOnly ReturnDate, string Reason,
    decimal SubTotal, decimal TaxTotal, decimal Total,
    decimal WithholdingTaxAmount, decimal RetentionAmount, decimal CreditedToCustomer,
    string? CreatedBy, DateTime CreatedAt,
    IReadOnlyList<SalesReturnLineDto> Lines);

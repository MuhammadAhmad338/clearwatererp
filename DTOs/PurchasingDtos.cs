using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.DTOs;

// ---------- Requests ----------

/// <summary>
/// One line on a purchase order or bill. discountPercent and taxPercent are 0–100.
/// Stock products bring stock in when the bill is posted; service products (freight, labour) only add to the amount.
/// purchaseOrderLineId: on a bill, the order line this receives against (optional).
/// </summary>
public record PurchaseLineRequest(
    Guid ProductId,
    decimal Quantity,
    decimal UnitCost,
    decimal DiscountPercent = 0,
    decimal TaxPercent = 0,
    Guid? PurchaseOrderLineId = null);

/// <summary>orderDate defaults to today.</summary>
public record SavePurchaseOrderRequest(
    Guid SupplierId,
    Guid WarehouseId,
    DateOnly? OrderDate,
    DateOnly? ExpectedDate,
    string? Notes,
    List<PurchaseLineRequest> Lines);

/// <summary>
/// billDate defaults to today; dueDate defaults to billDate + the supplier's payment terms.
/// post: true saves and posts in one step (stock in, supplier balance up). false keeps it as an editable draft.
/// </summary>
public record SavePurchaseBillRequest(
    Guid SupplierId,
    Guid WarehouseId,
    Guid? PurchaseOrderId,
    DateOnly? BillDate,
    DateOnly? DueDate,
    string? SupplierInvoiceNumber,
    string? Notes,
    List<PurchaseLineRequest> Lines,
    bool Post = false);

public record VoidPurchaseBillRequest(string Reason);

public record PurchaseReturnLineRequest(Guid PurchaseBillLineId, decimal Quantity);

/// <summary>returnDate defaults to today. Lines refer to lines of the posted bill.</summary>
public record CreatePurchaseReturnRequest(
    Guid PurchaseBillId,
    DateOnly? ReturnDate,
    string Reason,
    List<PurchaseReturnLineRequest> Lines);

public class PurchaseOrderQuery : PagedQuery
{
    public PurchaseOrderStatus? Status { get; set; }
    public Guid? SupplierId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    /// <summary>Order number or supplier name.</summary>
    public string? Search { get; set; }
}

public class PurchaseBillQuery : PagedQuery
{
    public PurchaseBillStatus? Status { get; set; }
    public Guid? SupplierId { get; set; }
    public Guid? PurchaseOrderId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    /// <summary>Bill number, supplier invoice number or supplier name.</summary>
    public string? Search { get; set; }
}

public class PurchaseReturnQuery : PagedQuery
{
    public Guid? SupplierId { get; set; }
    public Guid? PurchaseBillId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

// ---------- Responses ----------

public record PurchaseOrderSummaryDto(
    Guid Id, string Number, PurchaseOrderStatus Status,
    Guid SupplierId, string SupplierCode, string SupplierName, string WarehouseName,
    DateOnly OrderDate, DateOnly? ExpectedDate, decimal Total, DateTime CreatedAt);

public record PurchaseOrderLineDto(
    Guid Id, int LineNumber, Guid ProductId, string Sku, string ProductName, string Unit,
    decimal Quantity, decimal ReceivedQuantity, decimal RemainingQuantity,
    decimal UnitCost, decimal DiscountPercent, decimal TaxPercent, decimal LineTotal);

public record PurchaseOrderDto(
    Guid Id, string Number, PurchaseOrderStatus Status,
    Guid SupplierId, string SupplierCode, string SupplierName,
    Guid WarehouseId, string WarehouseName,
    DateOnly OrderDate, DateOnly? ExpectedDate, string? Notes,
    decimal SubTotal, decimal DiscountTotal, decimal TaxTotal, decimal Total,
    string? CreatedBy, DateTime CreatedAt,
    IReadOnlyList<PurchaseOrderLineDto> Lines);

/// <summary>number is null while the bill is a draft.</summary>
public record PurchaseBillSummaryDto(
    Guid Id, string? Number, PurchaseBillStatus Status,
    Guid SupplierId, string SupplierCode, string SupplierName, string WarehouseName,
    DateOnly BillDate, DateOnly DueDate, string? SupplierInvoiceNumber,
    string? PurchaseOrderNumber, decimal Total, DateTime CreatedAt);

public record PurchaseBillLineDto(
    Guid Id, int LineNumber, Guid ProductId, string Sku, string ProductName, string Unit, ProductType ProductType,
    Guid? PurchaseOrderLineId, decimal Quantity, decimal ReturnedQuantity,
    decimal UnitCost, decimal DiscountPercent, decimal TaxPercent,
    decimal NetAmount, decimal TaxAmount, decimal LineTotal);

public record PurchaseBillDto(
    Guid Id, string? Number, PurchaseBillStatus Status,
    Guid SupplierId, string SupplierCode, string SupplierName,
    Guid WarehouseId, string WarehouseName,
    Guid? PurchaseOrderId, string? PurchaseOrderNumber,
    DateOnly BillDate, DateOnly DueDate, string? SupplierInvoiceNumber, string? Notes,
    decimal SubTotal, decimal DiscountTotal, decimal TaxTotal, decimal Total,
    decimal ReturnedTotal,
    DateTime? PostedAt, DateTime? VoidedAt, string? VoidReason,
    string? CreatedBy, DateTime CreatedAt,
    IReadOnlyList<PurchaseBillLineDto> Lines);

public record PurchaseReturnLineDto(
    Guid Id, Guid PurchaseBillLineId, Guid ProductId, string Sku, string ProductName,
    decimal Quantity, decimal NetAmount, decimal TaxAmount, decimal LineTotal);

public record PurchaseReturnDto(
    Guid Id, string Number, Guid PurchaseBillId, string? BillNumber,
    Guid SupplierId, string SupplierCode, string SupplierName, Guid WarehouseId,
    DateOnly ReturnDate, string Reason,
    decimal SubTotal, decimal TaxTotal, decimal Total,
    string? CreatedBy, DateTime CreatedAt,
    IReadOnlyList<PurchaseReturnLineDto> Lines);

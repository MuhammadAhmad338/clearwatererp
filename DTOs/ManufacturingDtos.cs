using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.DTOs;

// ---------- Requests ----------

/// <summary>quantity: needed for the BOM's outputQuantity, before wastage. wastagePercent: normal loss on top, 0–100.</summary>
public record BomLineRequest(Guid ComponentId, decimal Quantity, decimal WastagePercent = 0, string? Notes = null);

/// <summary>
/// Leave code empty to auto-number (BOM-00001). outputQuantity: how many finished units the lines make (usually 1).
/// labourCostPerUnit / overheadCostPerUnit: estimates added to the finished goods' cost when produced.
/// isDefault: the BOM used for this product when none is chosen; setting it un-defaults the product's other BOMs.
/// </summary>
public record SaveBomRequest(
    string? Code,
    string Name,
    Guid ProductId,
    string? Notes,
    List<BomLineRequest> Lines,
    decimal OutputQuantity = 1,
    decimal LabourCostPerUnit = 0,
    decimal OverheadCostPerUnit = 0,
    bool IsDefault = true,
    bool IsActive = true);

public class BomQuery : PagedQuery
{
    public Guid? ProductId { get; set; }
    /// <summary>Default true. false lists inactive BOMs.</summary>
    public bool? IsActive { get; set; }
    /// <summary>Code, name or product name/SKU.</summary>
    public string? Search { get; set; }
}

/// <summary>
/// billOfMaterialsId: the recipe; omit to use the product's default BOM (then productId is required).
/// The WIP warehouse (factory floor) must differ from the raw material and finished goods warehouses.
/// startDate defaults to today.
/// </summary>
public record SaveProductionOrderRequest(
    Guid? BillOfMaterialsId,
    Guid? ProductId,
    decimal PlannedQuantity,
    Guid RawMaterialWarehouseId,
    Guid WipWarehouseId,
    Guid FinishedGoodsWarehouseId,
    Guid? SalesOrderId,
    DateOnly? StartDate,
    DateOnly? DueDate,
    string? Notes);

public record ProductionMaterialLine(Guid ProductionOrderLineId, decimal Quantity);

/// <summary>Raw material store → WIP. lines omitted = everything still needed for the planned quantity (BOM + expected wastage).</summary>
public record IssueMaterialRequest(DateOnly? EntryDate, string? Note, List<ProductionMaterialLine>? Lines);

/// <summary>Unused material WIP → raw material store.</summary>
public record ReturnMaterialRequest(DateOnly? EntryDate, string? Note, List<ProductionMaterialLine> Lines);

/// <summary>Finished units received into the finished goods warehouse. Can be partial (25 of 100).</summary>
public record RecordOutputRequest(decimal Quantity, DateOnly? EntryDate, string? Note);

/// <summary>Writes off whatever is still in WIP for this order as wastage. Return good leftovers first.</summary>
public record CompleteProductionRequest(DateOnly? EntryDate, string? Note);

public class ProductionOrderQuery : PagedQuery
{
    public ProductionOrderStatus? Status { get; set; }
    public Guid? ProductId { get; set; }
    public Guid? SalesOrderId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    /// <summary>Order number or product name/SKU.</summary>
    public string? Search { get; set; }
}

/// <summary>Completed production orders whose completion falls in the range (by completion date).</summary>
public class WastageReportQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? ProductId { get; set; }
    public Guid? ComponentId { get; set; }
}

// ---------- Responses ----------

public record BomSummaryDto(
    Guid Id, string Code, string Name, Guid ProductId, string ProductSku, string ProductName,
    decimal OutputQuantity, int LineCount, bool IsDefault, bool IsActive);

/// <summary>Costs use each component's current average cost. quantityWithWastage = quantity × (1 + wastage%).</summary>
public record BomLineDto(
    Guid Id, int LineNumber, Guid ComponentId, string Sku, string Name, string Unit,
    decimal Quantity, decimal WastagePercent, decimal QuantityWithWastage,
    decimal UnitCost, decimal EstimatedCost, string? Notes);

/// <summary>
/// Estimates per finished unit at today's costs: material (with wastage) + labour + overhead = estimatedUnitCost.
/// estimatedMarginPerUnit = the product's sale price − estimatedUnitCost.
/// </summary>
public record BomDto(
    Guid Id, string Code, string Name, Guid ProductId, string ProductSku, string ProductName, string Unit,
    decimal OutputQuantity, decimal LabourCostPerUnit, decimal OverheadCostPerUnit,
    bool IsDefault, bool IsActive, string? Notes,
    decimal EstimatedMaterialCostPerUnit, decimal EstimatedUnitCost, decimal ProductSalePrice, decimal EstimatedMarginPerUnit,
    IReadOnlyList<BomLineDto> Lines);

public record ProductionOrderSummaryDto(
    Guid Id, string Number, ProductionOrderStatus Status,
    Guid ProductId, string ProductSku, string ProductName,
    decimal PlannedQuantity, decimal ProducedQuantity,
    DateOnly StartDate, DateOnly? DueDate, string? SalesOrderNumber, DateTime CreatedAt);

/// <summary>
/// plannedQuantity: needed for the whole order including expected wastage. stillToIssue: planned − (issued − returned).
/// inWip: on the factory floor for this order now.
/// For what has been produced: standardQuantity (no wastage), expectedWastage, actualUsed (consumed + written off),
/// actualWastage = actualUsed − standard, actualWastagePercent of standard. overWastage: more lost than the BOM allows.
/// </summary>
public record ProductionOrderLineDto(
    Guid Id, int LineNumber, Guid ComponentId, string Sku, string Name, string Unit,
    decimal QuantityPerUnit, decimal WastagePercent,
    decimal PlannedQuantity, decimal StillToIssue,
    decimal IssuedQuantity, decimal ReturnedQuantity, decimal ConsumedQuantity, decimal WrittenOffQuantity, decimal InWip,
    decimal IssuedValue, decimal ReturnedValue, decimal ConsumedValue, decimal WrittenOffValue,
    decimal StandardQuantity, decimal ExpectedWastage, decimal ActualUsed, decimal ActualWastage,
    decimal? ActualWastagePercent, bool OverWastage);

public record ProductionEntryLineDto(Guid ComponentId, string Sku, string Name, decimal Quantity, decimal Value);

public record ProductionEntryDto(
    Guid Id, ProductionEntryType Type, DateOnly EntryDate, decimal OutputQuantity, decimal Value,
    string? Note, string? CreatedBy, DateTime CreatedAt, IReadOnlyList<ProductionEntryLineDto> Lines);

/// <summary>
/// materialCost = consumed + written off. wastageCost = written off (lost beyond the BOM's expected wastage).
/// outputValue = what finished goods went into stock at (consumed material + labour + overhead); unitCost = outputValue ÷ produced.
/// </summary>
public record ProductionOrderDto(
    Guid Id, string Number, ProductionOrderStatus Status,
    Guid ProductId, string ProductSku, string ProductName, string Unit,
    Guid? BillOfMaterialsId, string? BomCode,
    Guid? SalesOrderId, string? SalesOrderNumber,
    Guid RawMaterialWarehouseId, string RawMaterialWarehouseName,
    Guid WipWarehouseId, string WipWarehouseName,
    Guid FinishedGoodsWarehouseId, string FinishedGoodsWarehouseName,
    decimal PlannedQuantity, decimal ProducedQuantity, decimal RemainingQuantity,
    DateOnly StartDate, DateOnly? DueDate, string? Notes,
    decimal LabourCostPerUnit, decimal OverheadCostPerUnit,
    decimal MaterialCost, decimal LabourCost, decimal OverheadCost, decimal WastageCost,
    decimal OutputValue, decimal? UnitCost,
    DateTime? CompletedAt, string? CreatedBy, DateTime CreatedAt,
    IReadOnlyList<ProductionOrderLineDto> Lines,
    IReadOnlyList<ProductionEntryDto> Entries);

/// <summary>
/// One component across completed orders. excessQuantity / excessValue: used beyond BOM + expected wastage,
/// the number to watch for theft or careless cutting.
/// </summary>
public record WastageReportRowDto(
    Guid ComponentId, string Sku, string Name, string Unit, int OrderCount,
    decimal StandardQuantity, decimal ExpectedWastage, decimal ActualUsed, decimal ActualWastage,
    decimal ExpectedWastagePercent, decimal? ActualWastagePercent,
    decimal ExcessQuantity, decimal ExcessValue);

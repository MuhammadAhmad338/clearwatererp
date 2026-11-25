using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.DTOs;

// ---------- Categories ----------
public record CategoryDto(Guid Id, string Name, string? Description, int ProductCount);
public record SaveCategoryRequest(string Name, string? Description);

// ---------- Units ----------
public record UnitDto(Guid Id, string Name, string Symbol, bool AllowsDecimals, int ProductCount);
public record SaveUnitRequest(string Name, string Symbol, bool AllowsDecimals);

// ---------- Warehouses ----------
public record WarehouseDto(Guid Id, string Code, string Name, string? Address, bool IsDefault, bool IsActive);
public record SaveWarehouseRequest(string Code, string Name, string? Address, bool IsDefault, bool IsActive = true);

// ---------- Products ----------
public record ProductDto(
    Guid Id,
    string Sku,
    string? Barcode,
    string Name,
    string? Description,
    ProductType Type,
    Guid? CategoryId,
    string? CategoryName,
    Guid UnitId,
    string UnitSymbol,
    decimal CostPrice,
    decimal SalePrice,
    decimal ReorderLevel,
    bool IsActive,
    decimal OnHand,
    DateTime CreatedAt);

public record SaveProductRequest(
    string Sku,
    string? Barcode,
    string Name,
    string? Description,
    ProductType Type,
    Guid? CategoryId,
    Guid UnitId,
    decimal CostPrice,
    decimal SalePrice,
    decimal ReorderLevel,
    bool IsActive = true);

public class ProductQuery : PagedQuery
{
    /// <summary>Matches name, SKU or barcode.</summary>
    public string? Search { get; set; }
    public Guid? CategoryId { get; set; }
    public ProductType? Type { get; set; }
    /// <summary>Leave empty for active products only; false for inactive only.</summary>
    public bool? IsActive { get; set; }
}

// ---------- Stock ----------
public record StockLevelDto(
    Guid ProductId,
    string Sku,
    string ProductName,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal Quantity,
    string UnitSymbol);

public class StockLevelQuery : PagedQuery
{
    public Guid? WarehouseId { get; set; }
    public Guid? ProductId { get; set; }
    /// <summary>Matches product name, SKU or barcode.</summary>
    public string? Search { get; set; }
    /// <summary>Include rows whose quantity is 0.</summary>
    public bool IncludeZero { get; set; }
}

public record StockMovementDto(
    Guid Id,
    DateTime CreatedAt,
    Guid ProductId,
    string Sku,
    string ProductName,
    Guid WarehouseId,
    string WarehouseCode,
    StockMovementType Type,
    decimal Quantity,
    decimal BalanceAfter,
    decimal? UnitCost,
    string ReferenceType,
    Guid ReferenceId,
    string? Note,
    string? CreatedBy);

public class StockMovementQuery : PagedQuery
{
    public Guid? ProductId { get; set; }
    public Guid? WarehouseId { get; set; }
    public StockMovementType? Type { get; set; }
    public Guid? ReferenceId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

public record LowStockDto(Guid ProductId, string Sku, string Name, string UnitSymbol, decimal OnHand, decimal ReorderLevel);

/// <summary>
/// Opening stock or a stock adjustment in one warehouse.
/// Lines: positive Quantity adds stock, negative removes it. Opening stock lines must be positive.
/// </summary>
public record StockAdjustmentRequest(Guid WarehouseId, bool IsOpeningStock, string Reason, List<StockAdjustmentLine> Lines);
public record StockAdjustmentLine(Guid ProductId, decimal Quantity, decimal? UnitCost);

public record StockTransferRequest(Guid FromWarehouseId, Guid ToWarehouseId, string? Note, List<StockTransferLine> Lines);
public record StockTransferLine(Guid ProductId, decimal Quantity);

/// <summary>The movements a stock document produced. ReferenceId groups them.</summary>
public record StockDocumentResult(string ReferenceType, Guid ReferenceId, IReadOnlyList<StockMovementDto> Movements);

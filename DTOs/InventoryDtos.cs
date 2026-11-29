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
    ProductKind? Kind,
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

/// <summary>Kind: stock products only, defaults to TradingGood when omitted. Ignored (stored as null) for services.</summary>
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
    bool IsActive = true,
    ProductKind? Kind = null);

public class ProductQuery : PagedQuery
{
    /// <summary>Matches name, SKU or barcode.</summary>
    public string? Search { get; set; }
    public Guid? CategoryId { get; set; }
    public ProductType? Type { get; set; }
    /// <summary>Any of these kinds: ?kind=FinishedGood&amp;kind=TradingGood. Services (no kind) are left out when set.</summary>
    public List<ProductKind>? Kind { get; set; }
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
    string UnitSymbol,
    ProductKind? ProductKind);

public class StockLevelQuery : PagedQuery
{
    public Guid? WarehouseId { get; set; }
    public Guid? ProductId { get; set; }
    /// <summary>Matches product name, SKU or barcode.</summary>
    public string? Search { get; set; }
    /// <summary>Include rows whose quantity is 0.</summary>
    public bool IncludeZero { get; set; }
    /// <summary>Any of these product kinds: ?kind=RawMaterial.</summary>
    public List<ProductKind>? Kind { get; set; }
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
    string? CreatedBy,
    ProductKind? ProductKind);

public class StockMovementQuery : PagedQuery
{
    public Guid? ProductId { get; set; }
    public Guid? WarehouseId { get; set; }
    public StockMovementType? Type { get; set; }
    public Guid? ReferenceId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    /// <summary>Any of these product kinds: ?kind=RawMaterial.</summary>
    public List<ProductKind>? Kind { get; set; }
}

public record LowStockDto(Guid ProductId, string Sku, string Name, string UnitSymbol, decimal OnHand, decimal ReorderLevel, ProductKind? ProductKind);

public class LowStockQuery
{
    /// <summary>Any of these product kinds: ?kind=RawMaterial.</summary>
    public List<ProductKind>? Kind { get; set; }
}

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

namespace ClearwaterERP.Api.Entities;

public class Category : TenantEntity
{
    public required string Name { get; set; }
    public string? Description { get; set; }
}

/// <summary>Unit of measure, e.g. Piece (pcs), Kilogram (kg), Box (box).</summary>
public class Unit : TenantEntity
{
    public required string Name { get; set; }
    public required string Symbol { get; set; }

    /// <summary>False for countable things (pieces, boxes): quantities must be whole numbers.</summary>
    public bool AllowsDecimals { get; set; }
}

/// <summary>A place stock is kept: a warehouse, godown, shop or store room.</summary>
public class Warehouse : TenantEntity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Address { get; set; }

    /// <summary>Exactly one warehouse per company is the default. It's used when a document doesn't name one.</summary>
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// What a stock product is for. It only drives filtering and suggestions (product vs raw material pages,
/// pickers, stock reports); nothing is blocked by it, so leftover raw material can still be sold.
/// </summary>
public enum ProductKind
{
    /// <summary>Bought to be used in production (wood, foam, fabric...).</summary>
    RawMaterial,
    /// <summary>Made in-house from a BOM.</summary>
    FinishedGood,
    /// <summary>Bought and resold as is.</summary>
    TradingGood,
}

public enum ProductType
{
    /// <summary>A physical item whose stock is tracked.</summary>
    Stock,
    /// <summary>Sold but not stocked: labour, delivery, consulting...</summary>
    Service
}

public class Product : TenantEntity
{
    /// <summary>Unique per company.</summary>
    public required string Sku { get; set; }

    /// <summary>Optional, unique per company when set.</summary>
    public string? Barcode { get; set; }

    public required string Name { get; set; }
    public string? Description { get; set; }
    public ProductType Type { get; set; } = ProductType.Stock;
    /// <summary>Stock products only; null for services.</summary>
    public ProductKind? Kind { get; set; } = ProductKind.TradingGood;

    public Guid? CategoryId { get; set; }
    public Category? Category { get; set; }

    public Guid UnitId { get; set; }
    public Unit Unit { get; set; } = null!;

    public decimal CostPrice { get; set; }
    public decimal SalePrice { get; set; }

    /// <summary>When total stock falls to or below this, the product shows up in the low-stock report. 0 = don't alert.</summary>
    public decimal ReorderLevel { get; set; }

    public bool IsActive { get; set; } = true;

    public List<StockLevel> StockLevels { get; set; } = [];
}

/// <summary>
/// Current quantity of one product in one warehouse. Only StockService changes it,
/// always together with a StockMovement row, so the two can't disagree.
/// </summary>
public class StockLevel : TenantEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public decimal Quantity { get; set; }
}

public enum StockMovementType
{
    OpeningStock,
    AdjustmentIn,
    AdjustmentOut,
    TransferIn,
    TransferOut,
    PurchaseReceipt,
    PurchaseReturn,
    /// <summary>Reverses the receipt of a voided purchase bill.</summary>
    PurchaseVoid,
    /// <summary>Goods sent out on a delivery challan.</summary>
    Delivery,
    /// <summary>Puts back the stock of a voided delivery challan.</summary>
    DeliveryVoid,
    /// <summary>Goods sold on an invoice that wasn't billing a challan.</summary>
    Sale,
    /// <summary>Puts back the stock of a voided sales invoice.</summary>
    SaleVoid,
    SalesReturn,
    /// <summary>Raw material store → WIP for a production order (out of one, into the other).</summary>
    ProductionIssue,
    /// <summary>Unused material WIP → raw material store.</summary>
    ProductionReturn,
    /// <summary>Components used up from WIP by finished output.</summary>
    ProductionConsumption,
    /// <summary>Finished goods received from production.</summary>
    ProductionOutput,
    /// <summary>Leftover WIP written off when a production order is completed.</summary>
    ProductionWastage,
}

/// <summary>
/// The stock ledger: one row for every change to stock, never edited or deleted.
/// Quantity is signed (+ in, - out). BalanceAfter is that warehouse's quantity right after this movement.
/// </summary>
public class StockMovement : TenantEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;

    public StockMovementType Type { get; set; }
    public decimal Quantity { get; set; }
    public decimal BalanceAfter { get; set; }
    public decimal? UnitCost { get; set; }

    /// <summary>What caused this movement, e.g. "Adjustment", "Transfer", later "SalesInvoice". Rows from one document share a ReferenceId.</summary>
    public required string ReferenceType { get; set; }
    public Guid ReferenceId { get; set; }

    public string? Note { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

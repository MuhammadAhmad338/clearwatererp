namespace ClearwaterERP.Api.Entities;

/// <summary>
/// Bill of materials: the recipe for one finished product, e.g. "Standard Army Single Bed".
/// Lines say how much of each component makes OutputQuantity units (usually 1), and how much
/// extra is normally lost in cutting (WastagePercent). A product can have several BOMs; one is the default.
/// Production orders copy the lines when created, so editing a BOM never changes orders already running.
/// </summary>
public class BillOfMaterials : TenantEntity
{
    /// <summary>Unique per company. Generated (BOM-00001) when not given.</summary>
    public required string Code { get; set; }
    public required string Name { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    /// <summary>How many finished units the line quantities make. Usually 1.</summary>
    public decimal OutputQuantity { get; set; } = 1;
    /// <summary>Estimated labour (mazdoori) per finished unit, added to its cost when produced.</summary>
    public decimal LabourCostPerUnit { get; set; }
    /// <summary>Estimated factory overhead (bijli, diesel, machine wear) per finished unit, added to its cost.</summary>
    public decimal OverheadCostPerUnit { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
    public List<BillOfMaterialsLine> Lines { get; set; } = [];
}

public class BillOfMaterialsLine : TenantEntity
{
    public Guid BillOfMaterialsId { get; set; }
    public int LineNumber { get; set; }
    public Guid ComponentId { get; set; }
    public Product Component { get; set; } = null!;
    /// <summary>Quantity needed for the BOM's OutputQuantity, before wastage (e.g. 4.5 CFT of shisham).</summary>
    public decimal Quantity { get; set; }
    /// <summary>Normal loss on top of Quantity: off-cuts, sanding, spillage. 0–100.</summary>
    public decimal WastagePercent { get; set; }
    public string? Notes { get; set; }
}

public enum ProductionOrderStatus
{
    /// <summary>Being planned; can still be edited.</summary>
    Draft,
    /// <summary>Approved for the factory floor; material can be issued.</summary>
    Released,
    /// <summary>Material issued or output received.</summary>
    InProgress,
    /// <summary>Closed: leftover material in WIP was written off as wastage.</summary>
    Completed,
    Cancelled,
}

/// <summary>
/// A production batch / job card, e.g. "100 beds for Army Tender #24".
/// Raw material store → (issue) → WIP / factory floor → (output) → finished goods godown.
/// </summary>
public class ProductionOrder : TenantEntity
{
    public required string Number { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public Guid? BillOfMaterialsId { get; set; }
    public BillOfMaterials? BillOfMaterials { get; set; }
    /// <summary>Optional: the customer order this batch is for.</summary>
    public Guid? SalesOrderId { get; set; }
    public SalesOrder? SalesOrder { get; set; }

    public Guid RawMaterialWarehouseId { get; set; }
    public Warehouse RawMaterialWarehouse { get; set; } = null!;
    public Guid WipWarehouseId { get; set; }
    public Warehouse WipWarehouse { get; set; } = null!;
    public Guid FinishedGoodsWarehouseId { get; set; }
    public Warehouse FinishedGoodsWarehouse { get; set; } = null!;

    public decimal PlannedQuantity { get; set; }
    public decimal ProducedQuantity { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public ProductionOrderStatus Status { get; set; } = ProductionOrderStatus.Draft;
    public string? Notes { get; set; }

    /// <summary>Copied from the BOM.</summary>
    public decimal LabourCostPerUnit { get; set; }
    public decimal OverheadCostPerUnit { get; set; }

    /// <summary>Value of finished goods received so far (material consumed + labour + overhead).</summary>
    public decimal OutputValue { get; set; }

    public DateTime? CompletedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public List<ProductionOrderLine> Lines { get; set; } = [];
}

/// <summary>
/// One component of a production order, with running totals of what happened to it.
/// In WIP for this order = Issued − Returned − Consumed − WrittenOff (same for the values).
/// </summary>
public class ProductionOrderLine : TenantEntity
{
    public Guid ProductionOrderId { get; set; }
    public int LineNumber { get; set; }
    public Guid ComponentId { get; set; }
    public Product Component { get; set; } = null!;
    /// <summary>Needed per finished unit, before wastage.</summary>
    public decimal QuantityPerUnit { get; set; }
    public decimal WastagePercent { get; set; }

    public decimal IssuedQuantity { get; set; }
    public decimal IssuedValue { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal ReturnedValue { get; set; }
    /// <summary>Used up by output received (BOM quantity + expected wastage per unit produced).</summary>
    public decimal ConsumedQuantity { get; set; }
    public decimal ConsumedValue { get; set; }
    /// <summary>Left in WIP when the order was completed: lost beyond the expected wastage.</summary>
    public decimal WrittenOffQuantity { get; set; }
    public decimal WrittenOffValue { get; set; }
}

public enum ProductionEntryType
{
    /// <summary>Raw material store → WIP.</summary>
    Issue,
    /// <summary>WIP → raw material store (unused material).</summary>
    Return,
    /// <summary>Finished goods received; components consumed from WIP.</summary>
    Output,
    /// <summary>Leftover WIP written off as wastage when the order is completed.</summary>
    WriteOff,
}

/// <summary>The history of a production order: every issue, return, output and write-off. Its id is the stock movements' reference.</summary>
public class ProductionEntry : TenantEntity
{
    public Guid ProductionOrderId { get; set; }
    public ProductionEntryType Type { get; set; }
    public DateOnly EntryDate { get; set; }
    /// <summary>Output only: finished units received.</summary>
    public decimal OutputQuantity { get; set; }
    /// <summary>Output: value of the finished goods. Others: value of the material moved.</summary>
    public decimal Value { get; set; }
    public string? Note { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public List<ProductionEntryLine> Lines { get; set; } = [];
}

public class ProductionEntryLine : TenantEntity
{
    public Guid ProductionEntryId { get; set; }
    public Guid ProductionOrderLineId { get; set; }
    public Guid ComponentId { get; set; }
    public Product Component { get; set; } = null!;
    public decimal Quantity { get; set; }
    public decimal Value { get; set; }
}

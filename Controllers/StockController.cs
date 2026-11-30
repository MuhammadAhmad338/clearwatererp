using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Services.Inventory;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

[ApiController]
[Route("api/stock")]
[Tags("Inventory")]
public class StockController(StockReportService reports, StockDocumentService documents) : ControllerBase
{
    /// <summary>On-hand quantity per product per warehouse.</summary>
    [HttpGet("levels")]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<PagedResult<StockLevelDto>>> Levels([FromQuery] StockLevelQuery query, CancellationToken ct) =>
        Ok(await reports.GetLevelsAsync(query, ct));

    /// <summary>The stock ledger, newest first. Filter by product to see a product's full history.</summary>
    [HttpGet("movements")]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<PagedResult<StockMovementDto>>> Movements([FromQuery] StockMovementQuery query, CancellationToken ct) =>
        Ok(await reports.GetMovementsAsync(query, ct));

    /// <summary>Products at or below their reorder level, most urgent first.</summary>
    [HttpGet("low")]
    [HasPermission(Permissions.InventoryView)]
    public async Task<ActionResult<List<LowStockDto>>> LowStock([FromQuery] LowStockQuery query, CancellationToken ct) =>
        Ok(await reports.GetLowStockAsync(query, ct));

    /// <summary>
    /// Post opening stock (isOpeningStock: true) or an adjustment such as a count correction, damage or loss.
    /// Positive quantities add stock and negative ones remove it.
    /// </summary>
    [HttpPost("adjustments")]
    [HasPermission(Permissions.StockAdjust)]
    public async Task<ActionResult<StockDocumentResult>> Adjust(StockAdjustmentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await documents.AdjustAsync(request, ct));

    /// <summary>Move stock between two warehouses. Either every line succeeds or nothing changes.</summary>
    [HttpPost("transfers")]
    [HasPermission(Permissions.StockTransfer)]
    public async Task<ActionResult<StockDocumentResult>> Transfer(StockTransferRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await documents.TransferAsync(request, ct));
}

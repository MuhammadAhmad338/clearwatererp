using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Inventory;

/// <summary>Opening stock, adjustments and transfers: the stock documents users post directly.</summary>
public sealed class StockDocumentService(AppDbContext db, StockService stock, StockReportService reports)
{
    public const string OpeningStockReference = "OpeningStock";
    public const string AdjustmentReference = "Adjustment";
    public const string TransferReference = "Transfer";

    public async Task<StockDocumentResult> AdjustAsync(StockAdjustmentRequest request, CancellationToken ct)
    {
        // The same product listed twice on one document becomes one line.
        var lines = request.Lines
            .GroupBy(l => l.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(l => l.Quantity), UnitCost = g.Select(l => l.UnitCost).LastOrDefault(c => c is not null) })
            .ToList();

        if (lines.Any(l => l.Quantity == 0))
            throw new BusinessRuleException("A product's lines add up to zero. Remove it from the document.");

        var productIds = lines.Select(l => l.ProductId).ToList();

        if (request.IsOpeningStock)
        {
            var alreadyStocked = await db.StockMovements
                .Where(m => m.WarehouseId == request.WarehouseId && productIds.Contains(m.ProductId))
                .Select(m => m.Product.Name)
                .Distinct()
                .ToListAsync(ct);
            if (alreadyStocked.Count > 0)
                throw new BusinessRuleException(
                    $"Opening stock is only for products with no history in this warehouse. Use an adjustment for: {string.Join(", ", alreadyStocked)}.");
        }

        // Default the cost of incoming stock to the product's cost price.
        var costPrices = await db.Products.Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.CostPrice, ct);

        var changes = lines.Select(l => new StockChange(
            l.ProductId,
            request.WarehouseId,
            l.Quantity,
            request.IsOpeningStock ? StockMovementType.OpeningStock
                : l.Quantity > 0 ? StockMovementType.AdjustmentIn
                : StockMovementType.AdjustmentOut,
            l.Quantity > 0 ? l.UnitCost ?? costPrices.GetValueOrDefault(l.ProductId) : null)).ToList();

        var referenceType = request.IsOpeningStock ? OpeningStockReference : AdjustmentReference;
        var referenceId = Guid.CreateVersion7();
        await stock.ApplyAsync(changes, referenceType, referenceId, request.Reason.Trim(), ct);

        return new StockDocumentResult(referenceType, referenceId, await reports.GetByReferenceAsync(referenceId, ct));
    }

    public async Task<StockDocumentResult> TransferAsync(StockTransferRequest request, CancellationToken ct)
    {
        var lines = request.Lines
            .GroupBy(l => l.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToList();

        // Out of one warehouse and into the other in a single transaction: all or nothing.
        var changes = lines.SelectMany(l => new[]
        {
            new StockChange(l.ProductId, request.FromWarehouseId, -l.Quantity, StockMovementType.TransferOut),
            new StockChange(l.ProductId, request.ToWarehouseId, l.Quantity, StockMovementType.TransferIn),
        }).ToList();

        var referenceId = Guid.CreateVersion7();
        await stock.ApplyAsync(changes, TransferReference, referenceId, request.Note?.Trim(), ct);

        return new StockDocumentResult(TransferReference, referenceId, await reports.GetByReferenceAsync(referenceId, ct));
    }
}

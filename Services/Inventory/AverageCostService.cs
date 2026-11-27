using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Services.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Inventory;

/// <summary>Stock coming in at a known value: purchase bill lines, finished goods from production.</summary>
public readonly record struct CostedReceipt(Guid ProductId, decimal Quantity, decimal Value);

/// <summary>
/// Keeps each product's cost price at the weighted average of what is in stock.
/// Call it BEFORE the stock is added, inside the same transaction.
/// </summary>
public sealed class AverageCostService(AppDbContext db, ICurrentUser currentUser)
{
    /// <summary>
    /// New cost = (stock on hand × current cost + value received) ÷ (on hand + received), across all warehouses.
    /// The products are locked first, so two documents for the same product can't both read the old cost.
    /// </summary>
    public async Task UpdateAsync(IEnumerable<CostedReceipt> receipts, CancellationToken ct)
    {
        var received = receipts.GroupBy(r => r.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(r => r.Quantity), Value = g.Sum(r => r.Value) })
            .Where(r => r.Quantity > 0)
            .ToList();
        if (received.Count == 0) return;
        var ids = received.Select(r => r.ProductId).ToList();

        await db.LockRowsAsync("products", ids, currentUser.TenantId!.Value, ct);
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var onHand = await db.StockLevels.Where(s => ids.Contains(s.ProductId))
            .GroupBy(s => s.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(s => s.Quantity) })
            .ToDictionaryAsync(x => x.ProductId, x => x.Quantity, ct);

        foreach (var r in received)
        {
            var product = products[r.ProductId];
            var existing = Math.Max(0, onHand.GetValueOrDefault(r.ProductId));
            var cost = (existing * product.CostPrice + r.Value) / (existing + r.Quantity);
            product.CostPrice = LineAmounts.Round(cost);
        }
    }
}

using System.Data.Common;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ClearwaterERP.Api.Services.Inventory;

/// <summary>One change to one product's stock in one warehouse. Quantity is signed: + in, - out.</summary>
public record StockChange(Guid ProductId, Guid WarehouseId, decimal Quantity, StockMovementType Type, decimal? UnitCost = null);

/// <summary>
/// THE ONLY PLACE STOCK CHANGES. Adjustments and transfers use it today; sales invoices,
/// purchase bills and returns will call <see cref="ApplyAsync"/> too.
///
/// Each change updates stock_levels with a single atomic SQL statement and writes a
/// stock_movements row, all in one transaction. Removing stock only succeeds while enough
/// is on hand, so two people selling the last unit at the same moment can't both succeed.
/// </summary>
public sealed class StockService(AppDbContext db, ICurrentUser currentUser)
{
    public async Task<List<StockMovement>> ApplyAsync(
        IReadOnlyCollection<StockChange> changes,
        string referenceType,
        Guid referenceId,
        string? note,
        CancellationToken ct)
    {
        if (changes.Count == 0)
            throw new BusinessRuleException("A stock document needs at least one line.");
        if (changes.Any(c => c.Quantity == 0))
            throw new BusinessRuleException("Stock quantities cannot be zero.");

        var tenantId = currentUser.TenantId ?? throw new UnauthorizedException("Not signed in.");
        var products = await LoadAndValidateAsync(changes, ct);

        // Join the caller's transaction if there is one (e.g. a sales invoice saving its lines
        // and stock together); otherwise run in our own.
        var ownTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            var movements = new List<StockMovement>(changes.Count);

            // Always lock rows in the same order, so two documents touching the same products can't deadlock.
            foreach (var change in changes.OrderBy(c => c.ProductId).ThenBy(c => c.WarehouseId))
            {
                var balance = await ApplyToStockLevelAsync(tenantId, change, ct);
                if (balance is null)
                {
                    var onHand = await db.StockLevels
                        .Where(s => s.ProductId == change.ProductId && s.WarehouseId == change.WarehouseId)
                        .Select(s => (decimal?)s.Quantity)
                        .FirstOrDefaultAsync(ct) ?? 0;
                    var product = products[change.ProductId];
                    throw new BusinessRuleException(
                        $"Not enough stock of '{product.Name}' ({product.Sku}): " +
                        $"{onHand:0.###} {product.Unit.Symbol} on hand, {-change.Quantity:0.###} needed.");
                }

                movements.Add(new StockMovement
                {
                    ProductId = change.ProductId,
                    WarehouseId = change.WarehouseId,
                    Type = change.Type,
                    Quantity = change.Quantity,
                    BalanceAfter = balance.Value,
                    UnitCost = change.UnitCost,
                    ReferenceType = referenceType,
                    ReferenceId = referenceId,
                    Note = note,
                    CreatedByUserId = currentUser.UserId,
                });
            }

            db.StockMovements.AddRange(movements);
            await db.SaveChangesAsync(ct);

            if (ownTransaction is not null)
                await ownTransaction.CommitAsync(ct);

            return movements;
        }
        finally
        {
            if (ownTransaction is not null)
                await ownTransaction.DisposeAsync(); // rolls back if not committed
        }
    }

    private async Task<Dictionary<Guid, Product>> LoadAndValidateAsync(IReadOnlyCollection<StockChange> changes, CancellationToken ct)
    {
        var productIds = changes.Select(c => c.ProductId).Distinct().ToList();
        var warehouseIds = changes.Select(c => c.WarehouseId).Distinct().ToList();

        // The tenant filter makes another company's products and warehouses count as "not found".
        var products = await db.Products.AsNoTracking().Include(p => p.Unit)
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
        var warehouses = await db.Warehouses.AsNoTracking()
            .Where(w => warehouseIds.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id, ct);

        foreach (var change in changes)
        {
            if (!products.TryGetValue(change.ProductId, out var product))
                throw new BusinessRuleException($"Product {change.ProductId} not found.");
            if (product.Type != ProductType.Stock)
                throw new BusinessRuleException($"'{product.Name}' is a service and has no stock.");
            if (!product.IsActive && change.Quantity > 0)
                throw new BusinessRuleException($"'{product.Name}' is inactive and can't receive stock.");
            if (!product.Unit.AllowsDecimals && change.Quantity != decimal.Truncate(change.Quantity))
                throw new BusinessRuleException($"'{product.Name}' is counted in {product.Unit.Name}; use whole numbers.");

            if (!warehouses.TryGetValue(change.WarehouseId, out var warehouse))
                throw new BusinessRuleException($"Warehouse {change.WarehouseId} not found.");
            if (!warehouse.IsActive)
                throw new BusinessRuleException($"Warehouse '{warehouse.Name}' is inactive.");
        }

        return products;
    }

    // Adding stock: create the row or add to it in one statement (safe if two requests create it at once).
    private const string IncreaseSql = """
        INSERT INTO stock_levels (id, tenant_id, product_id, warehouse_id, quantity, created_at)
        VALUES (@id, @tenant_id, @product_id, @warehouse_id, @quantity, now())
        ON CONFLICT (tenant_id, product_id, warehouse_id)
        DO UPDATE SET quantity = stock_levels.quantity + EXCLUDED.quantity, updated_at = now()
        RETURNING quantity
        """;

    // Removing stock: only succeeds if enough is on hand. No row returned = not enough stock.
    private const string DecreaseSql = """
        UPDATE stock_levels
        SET quantity = quantity + @quantity, updated_at = now()
        WHERE tenant_id = @tenant_id AND product_id = @product_id AND warehouse_id = @warehouse_id
          AND quantity + @quantity >= 0
        RETURNING quantity
        """;

    /// <returns>The new on-hand quantity, or null if there wasn't enough stock to remove.</returns>
    private async Task<decimal?> ApplyToStockLevelAsync(Guid tenantId, StockChange change, CancellationToken ct)
    {
        // Raw SQL bypasses EF's tenant filter, so tenant_id is always passed explicitly.
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = change.Quantity > 0 ? IncreaseSql : DecreaseSql;
        AddParameter(command, "id", Guid.CreateVersion7());
        AddParameter(command, "tenant_id", tenantId);
        AddParameter(command, "product_id", change.ProductId);
        AddParameter(command, "warehouse_id", change.WarehouseId);
        AddParameter(command, "quantity", change.Quantity);

        var result = await command.ExecuteScalarAsync(ct);
        return result is null or DBNull ? null : (decimal)result;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}

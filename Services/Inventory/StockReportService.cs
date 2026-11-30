using System.Linq.Expressions;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Inventory;

/// <summary>Read-only views of stock: levels per warehouse, the movement ledger, low stock.</summary>
public sealed class StockReportService(AppDbContext db)
{
    public async Task<PagedResult<StockLevelDto>> GetLevelsAsync(StockLevelQuery query, CancellationToken ct)
    {
        var levels = db.StockLevels.AsNoTracking();

        if (query.WarehouseId is { } warehouseId) levels = levels.Where(s => s.WarehouseId == warehouseId);
        if (query.ProductId is { } productId) levels = levels.Where(s => s.ProductId == productId);
        if (!query.IncludeZero) levels = levels.Where(s => s.Quantity != 0);
        if (query.Kind is { Count: > 0 } kinds) levels = levels.Where(s => s.Product.Kind != null && kinds.Contains(s.Product.Kind.Value));
        if (Search.Pattern(query.Search) is { } pattern)
        {
            levels = levels.Where(s =>
                EF.Functions.ILike(s.Product.Name, pattern, Search.Escape) ||
                EF.Functions.ILike(s.Product.Sku, pattern, Search.Escape) ||
                EF.Functions.ILike(s.Product.Barcode!, pattern, Search.Escape));
        }

        var total = await levels.CountAsync(ct);
        var items = await levels
            .OrderBy(s => s.Product.Name).ThenBy(s => s.Warehouse.Code)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(s => new StockLevelDto(
                s.ProductId, s.Product.Sku, s.Product.Name,
                s.WarehouseId, s.Warehouse.Code, s.Warehouse.Name,
                s.Quantity, s.Product.Unit.Symbol, s.Product.Kind))
            .ToListAsync(ct);

        return new PagedResult<StockLevelDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<PagedResult<StockMovementDto>> GetMovementsAsync(StockMovementQuery query, CancellationToken ct)
    {
        var movements = db.StockMovements.AsNoTracking();

        if (query.ProductId is { } productId) movements = movements.Where(m => m.ProductId == productId);
        if (query.WarehouseId is { } warehouseId) movements = movements.Where(m => m.WarehouseId == warehouseId);
        if (query.Type is { } type) movements = movements.Where(m => m.Type == type);
        if (query.ReferenceId is { } referenceId) movements = movements.Where(m => m.ReferenceId == referenceId);
        if (query.From is { } from) movements = movements.Where(m => m.CreatedAt >= from.ToUniversalTime());
        if (query.To is { } to) movements = movements.Where(m => m.CreatedAt < to.ToUniversalTime());
        if (query.Kind is { Count: > 0 } kinds) movements = movements.Where(m => m.Product.Kind != null && kinds.Contains(m.Product.Kind.Value));

        var total = await movements.CountAsync(ct);
        var items = await movements
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(ToMovementDto)
            .ToListAsync(ct);

        return new PagedResult<StockMovementDto>(items, query.Page, query.PageSize, total);
    }

    public Task<List<StockMovementDto>> GetByReferenceAsync(Guid referenceId, CancellationToken ct) =>
        db.StockMovements.AsNoTracking()
            .Where(m => m.ReferenceId == referenceId)
            .OrderBy(m => m.Product.Name).ThenBy(m => m.Quantity)
            .Select(ToMovementDto)
            .ToListAsync(ct);

    /// <summary>Active stock products whose total across all warehouses is at or below their reorder level.</summary>
    public Task<List<LowStockDto>> GetLowStockAsync(LowStockQuery query, CancellationToken ct)
    {
        var products = db.Products.AsNoTracking()
            .Where(p => p.IsActive && p.Type == ProductType.Stock && p.ReorderLevel > 0);
        if (query.Kind is { Count: > 0 } kinds) products = products.Where(p => p.Kind != null && kinds.Contains(p.Kind.Value));

        return products
            // Filter and sort on an anonymous type: EF can't translate conditions on a record's properties.
            .Select(p => new { Product = p, UnitSymbol = p.Unit.Symbol, OnHand = p.StockLevels.Sum(s => s.Quantity) })
            .Where(x => x.OnHand <= x.Product.ReorderLevel)
            .OrderBy(x => x.OnHand / x.Product.ReorderLevel).ThenBy(x => x.Product.Name)
            .Select(x => new LowStockDto(
                x.Product.Id, x.Product.Sku, x.Product.Name, x.UnitSymbol, x.OnHand, x.Product.ReorderLevel, x.Product.Kind))
            .ToListAsync(ct);
    }

    private Expression<Func<StockMovement, StockMovementDto>> ToMovementDto => m => new StockMovementDto(
        m.Id, m.CreatedAt,
        m.ProductId, m.Product.Sku, m.Product.Name,
        m.WarehouseId, m.Warehouse.Code,
        m.Type, m.Quantity, m.BalanceAfter, m.UnitCost,
        m.ReferenceType, m.ReferenceId, m.Note,
        db.Users.Where(u => u.Id == m.CreatedByUserId).Select(u => u.FullName).FirstOrDefault(),
        m.Product.Kind);
}

/// <summary>Builds safe ILIKE "contains" patterns: % and _ typed by the user are matched literally.</summary>
public static class Search
{
    public const string Escape = "\\";

    public static string? Pattern(string? term)
    {
        if (string.IsNullOrWhiteSpace(term)) return null;
        var escaped = term.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
        return $"%{escaped}%";
    }
}

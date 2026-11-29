using System.Linq.Expressions;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Subscriptions;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Inventory;

public sealed class ProductService(AppDbContext db, PlanLimitService limits)
{
    private static readonly Expression<Func<Product, ProductDto>> ToDto = p => new ProductDto(
        p.Id, p.Sku, p.Barcode, p.Name, p.Description, p.Type, p.Kind,
        p.CategoryId, p.Category != null ? p.Category.Name : null,
        p.UnitId, p.Unit.Symbol,
        p.CostPrice, p.SalePrice, p.ReorderLevel, p.IsActive,
        p.StockLevels.Sum(s => s.Quantity),
        p.CreatedAt);

    public async Task<PagedResult<ProductDto>> ListAsync(ProductQuery query, CancellationToken ct)
    {
        var products = db.Products.AsNoTracking()
            .Where(p => p.IsActive == (query.IsActive ?? true));

        if (query.CategoryId is { } categoryId) products = products.Where(p => p.CategoryId == categoryId);
        if (query.Type is { } type) products = products.Where(p => p.Type == type);
        if (query.Kind is { Count: > 0 } kinds) products = products.Where(p => p.Kind != null && kinds.Contains(p.Kind.Value));
        if (Search.Pattern(query.Search) is { } pattern)
        {
            products = products.Where(p =>
                EF.Functions.ILike(p.Name, pattern, Search.Escape) ||
                EF.Functions.ILike(p.Sku, pattern, Search.Escape) ||
                EF.Functions.ILike(p.Barcode!, pattern, Search.Escape));
        }

        var total = await products.CountAsync(ct);
        var items = await products
            .OrderBy(p => p.Name)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(ToDto)
            .ToListAsync(ct);

        return new PagedResult<ProductDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<ProductDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Products.AsNoTracking().Where(p => p.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Product not found.");

    /// <summary>For barcode scanners at the counter: exact match on barcode, then on SKU.</summary>
    public async Task<ProductDto> GetByCodeAsync(string code, CancellationToken ct)
    {
        var value = code.Trim();
        var sku = value.ToUpperInvariant();
        return await db.Products.AsNoTracking()
                   .Where(p => p.Barcode == value || p.Sku == sku)
                   .OrderBy(p => p.Barcode == value ? 0 : 1)
                   .Select(ToDto)
                   .FirstOrDefaultAsync(ct)
               ?? throw new NotFoundException($"No product with barcode or SKU '{value}'.");
    }

    public async Task<ProductDto> CreateAsync(SaveProductRequest request, CancellationToken ct)
    {
        if (request.IsActive)
            await limits.EnsureCanAddAsync(LimitedResource.Products, ct);

        var product = new Product { Sku = "", Name = "" };
        await ApplyAsync(product, request, ct);
        db.Products.Add(product);
        await SaveAsync(ct);
        return await GetAsync(product.Id, ct);
    }

    public async Task<ProductDto> UpdateAsync(Guid id, SaveProductRequest request, CancellationToken ct)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id, ct)
                      ?? throw new NotFoundException("Product not found.");

        var hasHistory = await db.StockMovements.AnyAsync(m => m.ProductId == id, ct);
        if (hasHistory && request.UnitId != product.UnitId)
            throw new BusinessRuleException("The unit can't change once the product has stock history; existing quantities would be misread.");
        if (hasHistory && request.Type != product.Type)
            throw new BusinessRuleException("A product with stock history can't change type.");
        if (!product.IsActive && request.IsActive)
            await limits.EnsureCanAddAsync(LimitedResource.Products, ct);

        await ApplyAsync(product, request, ct);
        await SaveAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>Only for products created by mistake. Anything with stock history must be deactivated instead, so the ledger stays complete.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id, ct)
                      ?? throw new NotFoundException("Product not found.");
        if (await db.StockMovements.AnyAsync(m => m.ProductId == id, ct))
            throw new BusinessRuleException("This product has stock history. Deactivate it instead (set isActive to false).");

        db.Products.Remove(product);
        await db.SaveChangesAsync(ct);
    }

    private async Task ApplyAsync(Product product, SaveProductRequest request, CancellationToken ct)
    {
        if (request.CategoryId is { } categoryId && !await db.Categories.AnyAsync(c => c.Id == categoryId, ct))
            throw new BusinessRuleException("Category not found.");
        if (!await db.Units.AnyAsync(u => u.Id == request.UnitId, ct))
            throw new BusinessRuleException("Unit not found.");

        var sku = request.Sku.Trim().ToUpperInvariant();
        var barcode = string.IsNullOrWhiteSpace(request.Barcode) ? null : request.Barcode.Trim();

        if (await db.Products.AnyAsync(p => p.Sku == sku && p.Id != product.Id, ct))
            throw new ConflictException($"SKU '{sku}' is already used by another product.");
        if (barcode is not null && await db.Products.AnyAsync(p => p.Barcode == barcode && p.Id != product.Id, ct))
            throw new ConflictException($"Barcode '{barcode}' is already used by another product.");

        product.Sku = sku;
        product.Barcode = barcode;
        product.Name = request.Name.Trim();
        product.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        product.Type = request.Type;
        product.Kind = request.Type == ProductType.Stock ? request.Kind ?? ProductKind.TradingGood : null;
        product.CategoryId = request.CategoryId;
        product.UnitId = request.UnitId;
        product.CostPrice = request.CostPrice;
        product.SalePrice = request.SalePrice;
        product.ReorderLevel = request.Type == ProductType.Stock ? request.ReorderLevel : 0;
        product.IsActive = request.IsActive;
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException("That SKU or barcode is already used by another product.");
        }
    }
}

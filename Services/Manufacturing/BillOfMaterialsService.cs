using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Manufacturing;

/// <summary>
/// Bills of materials (product recipes). Editing a BOM is always allowed: production orders keep
/// their own copy of the lines. A product's first BOM becomes its default automatically.
/// </summary>
public sealed class BillOfMaterialsService(AppDbContext db, NumberingService numbering)
{
    public async Task<PagedResult<BomSummaryDto>> ListAsync(BomQuery query, CancellationToken ct)
    {
        var boms = db.BillsOfMaterials.AsNoTracking().Where(b => b.IsActive == (query.IsActive ?? true));
        if (query.ProductId is { } productId) boms = boms.Where(b => b.ProductId == productId);
        if (Search.Pattern(query.Search) is { } pattern)
            boms = boms.Where(b =>
                EF.Functions.ILike(b.Code, pattern, Search.Escape) ||
                EF.Functions.ILike(b.Name, pattern, Search.Escape) ||
                EF.Functions.ILike(b.Product.Name, pattern, Search.Escape) ||
                EF.Functions.ILike(b.Product.Sku, pattern, Search.Escape));

        var total = await boms.CountAsync(ct);
        var items = await boms
            .OrderBy(b => b.Product.Name).ThenByDescending(b => b.IsDefault).ThenBy(b => b.Code)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(b => new BomSummaryDto(b.Id, b.Code, b.Name, b.ProductId, b.Product.Sku, b.Product.Name,
                b.OutputQuantity, b.Lines.Count, b.IsDefault, b.IsActive))
            .ToListAsync(ct);

        return new PagedResult<BomSummaryDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<BomDto> GetAsync(Guid id, CancellationToken ct)
    {
        var b = await db.BillsOfMaterials.AsNoTracking()
                    .Include(x => x.Product).ThenInclude(p => p.Unit)
                    .Include(x => x.Lines).ThenInclude(l => l.Component).ThenInclude(p => p.Unit)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Bill of materials not found.");

        var lines = b.Lines.OrderBy(l => l.LineNumber).Select(l =>
        {
            var withWastage = Math.Round(l.Quantity * (1 + l.WastagePercent / 100), 4, MidpointRounding.AwayFromZero);
            return new BomLineDto(l.Id, l.LineNumber, l.ComponentId, l.Component.Sku, l.Component.Name, l.Component.Unit.Symbol,
                l.Quantity, l.WastagePercent, withWastage, l.Component.CostPrice, LineAmounts.Round(withWastage * l.Component.CostPrice), l.Notes);
        }).ToList();

        var materialPerUnit = LineAmounts.Round(lines.Sum(l => l.EstimatedCost) / b.OutputQuantity);
        var unitCost = materialPerUnit + b.LabourCostPerUnit + b.OverheadCostPerUnit;

        return new BomDto(b.Id, b.Code, b.Name, b.ProductId, b.Product.Sku, b.Product.Name, b.Product.Unit.Symbol,
            b.OutputQuantity, b.LabourCostPerUnit, b.OverheadCostPerUnit, b.IsDefault, b.IsActive, b.Notes,
            materialPerUnit, unitCost, b.Product.SalePrice, b.Product.SalePrice - unitCost, lines);
    }

    public async Task<BomDto> CreateAsync(SaveBomRequest request, CancellationToken ct)
    {
        var id = await db.InTransactionAsync(async () =>
        {
            var code = string.IsNullOrWhiteSpace(request.Code) ? await NextFreeCodeAsync(ct) : request.Code.Trim().ToUpperInvariant();
            await EnsureCodeFreeAsync(code, null, ct);

            var bom = new BillOfMaterials { Code = code, Name = "" };
            await ApplyAsync(bom, request, ct);
            db.BillsOfMaterials.Add(bom);
            await SaveAsync(ct);
            return bom.Id;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Replaces the header and all lines. Production orders already created keep their own copy.</summary>
    public async Task<BomDto> UpdateAsync(Guid id, SaveBomRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var bom = await db.BillsOfMaterials.Include(b => b.Lines).FirstOrDefaultAsync(b => b.Id == id, ct)
                      ?? throw new NotFoundException("Bill of materials not found.");
            var code = string.IsNullOrWhiteSpace(request.Code) ? bom.Code : request.Code.Trim().ToUpperInvariant();
            await EnsureCodeFreeAsync(code, id, ct);
            bom.Code = code;

            db.BillOfMaterialsLines.RemoveRange(bom.Lines);
            bom.Lines = [];
            await ApplyAsync(bom, request, ct);
            // New lines already carry an id, so EF would assume they exist; mark them as new explicitly.
            db.BillOfMaterialsLines.AddRange(bom.Lines);
            await SaveAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Only for BOMs never used. Used ones are deactivated instead (isActive: false).</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var bom = await db.BillsOfMaterials.FirstOrDefaultAsync(b => b.Id == id, ct)
                  ?? throw new NotFoundException("Bill of materials not found.");
        if (await db.ProductionOrders.AnyAsync(o => o.BillOfMaterialsId == id, ct))
            throw new BusinessRuleException($"{bom.Code} has been used by production orders. Deactivate it instead.");
        db.BillsOfMaterials.Remove(bom);
        await db.SaveChangesAsync(ct);
    }

    // ---------- internals ----------

    private async Task ApplyAsync(BillOfMaterials bom, SaveBomRequest request, CancellationToken ct)
    {
        var ids = request.Lines.Select(l => l.ComponentId).Append(request.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Include(p => p.Unit)
            .Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        if (!products.TryGetValue(request.ProductId, out var product))
            throw new BusinessRuleException("Product not found.");
        if (product.Type != ProductType.Stock)
            throw new BusinessRuleException($"'{product.Name}' is a service. Only stock products can be manufactured.");
        PurchaseSupport.CheckWholeNumber(product, request.OutputQuantity);

        foreach (var line in request.Lines)
        {
            if (!products.TryGetValue(line.ComponentId, out var component))
                throw new BusinessRuleException($"Component {line.ComponentId} not found.");
            if (component.Type != ProductType.Stock)
                throw new BusinessRuleException($"'{component.Name}' is a service. Put labour and overheads in labourCostPerUnit / overheadCostPerUnit.");
            if (!component.IsActive)
                throw new BusinessRuleException($"'{component.Name}' is inactive.");
        }

        bom.Name = request.Name.Trim();
        bom.ProductId = product.Id;
        bom.OutputQuantity = request.OutputQuantity;
        bom.LabourCostPerUnit = request.LabourCostPerUnit;
        bom.OverheadCostPerUnit = request.OverheadCostPerUnit;
        bom.IsActive = request.IsActive;
        bom.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

        // One default per product: making this one default un-defaults the others; a product's only
        // active BOM is always its default.
        var others = await db.BillsOfMaterials.Where(b => b.ProductId == product.Id && b.Id != bom.Id).ToListAsync(ct);
        var wantsDefault = request.IsActive && (request.IsDefault || !others.Any(o => o.IsDefault && o.IsActive));
        if (wantsDefault)
        {
            foreach (var other in others.Where(o => o.IsDefault)) other.IsDefault = false;
            // Clear the old default first so the "one default per product" index never sees two.
            await db.SaveChangesAsync(ct);
        }
        bom.IsDefault = wantsDefault;

        var number = 1;
        foreach (var l in request.Lines)
        {
            bom.Lines.Add(new BillOfMaterialsLine
            {
                LineNumber = number++,
                ComponentId = l.ComponentId,
                Quantity = l.Quantity,
                WastagePercent = l.WastagePercent,
                Notes = string.IsNullOrWhiteSpace(l.Notes) ? null : l.Notes.Trim(),
            });
        }
    }

    private async Task<string> NextFreeCodeAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var code = await numbering.NextAsync(DocumentSeries.BillOfMaterials, ct);
            if (!await db.BillsOfMaterials.AnyAsync(b => b.Code == code, ct)) return code;
        }
        throw new ConflictException("Couldn't generate a free BOM code. Please enter one.");
    }

    private async Task EnsureCodeFreeAsync(string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.BillsOfMaterials.AnyAsync(b => b.Code == code && b.Id != exceptId, ct))
            throw new ConflictException($"BOM code '{code}' is already in use.");
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException("That BOM code is already in use, or the product got another default BOM at the same time. Try again.");
        }
    }
}

using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Inventory;

/// <summary>Categories and units of measure: the small lookup lists products refer to.</summary>
public sealed class CatalogService(AppDbContext db)
{
    // ---------- Categories ----------

    public Task<List<CategoryDto>> ListCategoriesAsync(CancellationToken ct) =>
        db.Categories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Description, db.Products.Count(p => p.CategoryId == c.Id)))
            .ToListAsync(ct);

    public async Task<CategoryDto> CreateCategoryAsync(SaveCategoryRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        await EnsureCategoryNameFreeAsync(name, null, ct);

        var category = new Category { Name = name, Description = request.Description?.Trim() };
        db.Categories.Add(category);
        await SaveAsync("category", ct);
        return new CategoryDto(category.Id, category.Name, category.Description, 0);
    }

    public async Task<CategoryDto> UpdateCategoryAsync(Guid id, SaveCategoryRequest request, CancellationToken ct)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct)
                       ?? throw new NotFoundException("Category not found.");
        var name = request.Name.Trim();
        await EnsureCategoryNameFreeAsync(name, id, ct);

        category.Name = name;
        category.Description = request.Description?.Trim();
        await SaveAsync("category", ct);
        return new CategoryDto(category.Id, category.Name, category.Description,
            await db.Products.CountAsync(p => p.CategoryId == id, ct));
    }

    public async Task DeleteCategoryAsync(Guid id, CancellationToken ct)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct)
                       ?? throw new NotFoundException("Category not found.");
        if (await db.Products.AnyAsync(p => p.CategoryId == id, ct))
            throw new BusinessRuleException("Products are in this category. Move them first.");

        db.Categories.Remove(category);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureCategoryNameFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var lower = name.ToLower();
        if (await db.Categories.AnyAsync(c => c.Name.ToLower() == lower && c.Id != exceptId, ct))
            throw new ConflictException($"A category named '{name}' already exists.");
    }

    // ---------- Units ----------

    public Task<List<UnitDto>> ListUnitsAsync(CancellationToken ct) =>
        db.Units.AsNoTracking()
            .OrderBy(u => u.Name)
            .Select(u => new UnitDto(u.Id, u.Name, u.Symbol, u.AllowsDecimals, db.Products.Count(p => p.UnitId == u.Id)))
            .ToListAsync(ct);

    public async Task<UnitDto> CreateUnitAsync(SaveUnitRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        await EnsureUnitNameFreeAsync(name, null, ct);

        var unit = new Unit { Name = name, Symbol = request.Symbol.Trim(), AllowsDecimals = request.AllowsDecimals };
        db.Units.Add(unit);
        await SaveAsync("unit", ct);
        return new UnitDto(unit.Id, unit.Name, unit.Symbol, unit.AllowsDecimals, 0);
    }

    public async Task<UnitDto> UpdateUnitAsync(Guid id, SaveUnitRequest request, CancellationToken ct)
    {
        var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == id, ct)
                   ?? throw new NotFoundException("Unit not found.");
        var name = request.Name.Trim();
        await EnsureUnitNameFreeAsync(name, id, ct);

        // Turning decimals off would make existing fractional stock invalid.
        if (unit.AllowsDecimals && !request.AllowsDecimals &&
            await db.StockLevels.AnyAsync(s => s.Product.UnitId == id && s.Quantity != Math.Floor(s.Quantity), ct))
            throw new BusinessRuleException("Some products in this unit have fractional stock, so decimals can't be turned off.");

        unit.Name = name;
        unit.Symbol = request.Symbol.Trim();
        unit.AllowsDecimals = request.AllowsDecimals;
        await SaveAsync("unit", ct);
        return new UnitDto(unit.Id, unit.Name, unit.Symbol, unit.AllowsDecimals,
            await db.Products.CountAsync(p => p.UnitId == id, ct));
    }

    public async Task DeleteUnitAsync(Guid id, CancellationToken ct)
    {
        var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == id, ct)
                   ?? throw new NotFoundException("Unit not found.");
        if (await db.Products.AnyAsync(p => p.UnitId == id, ct))
            throw new BusinessRuleException("Products use this unit. Change them first.");

        db.Units.Remove(unit);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureUnitNameFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var lower = name.ToLower();
        if (await db.Units.AnyAsync(u => u.Name.ToLower() == lower && u.Id != exceptId, ct))
            throw new ConflictException($"A unit named '{name}' already exists.");
    }

    private async Task SaveAsync(string what, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException($"A {what} with this name already exists.");
        }
    }
}

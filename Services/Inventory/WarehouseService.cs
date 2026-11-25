using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Subscriptions;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Inventory;

public sealed class WarehouseService(AppDbContext db, PlanLimitService limits)
{
    public Task<List<WarehouseDto>> ListAsync(bool includeInactive, CancellationToken ct) =>
        db.Warehouses.AsNoTracking()
            .Where(w => includeInactive || w.IsActive)
            .OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code)
            .Select(w => ToDto(w))
            .ToListAsync(ct);

    public async Task<WarehouseDto> GetAsync(Guid id, CancellationToken ct) =>
        ToDto(await FindAsync(id, ct));

    public async Task<WarehouseDto> CreateAsync(SaveWarehouseRequest request, CancellationToken ct)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        await EnsureCodeFreeAsync(code, null, ct);

        // A company's first warehouse is always the default.
        var makeDefault = request.IsDefault || !await db.Warehouses.AnyAsync(ct);
        if (request.IsActive || makeDefault)
            await limits.EnsureCanAddAsync(LimitedResource.Warehouses, ct);
        var warehouse = new Warehouse
        {
            Code = code,
            Name = request.Name.Trim(),
            Address = request.Address?.Trim(),
            IsActive = request.IsActive || makeDefault,
        };
        db.Warehouses.Add(warehouse);

        await SaveWithDefaultAsync(warehouse, makeDefault, ct);
        return ToDto(warehouse);
    }

    public async Task<WarehouseDto> UpdateAsync(Guid id, SaveWarehouseRequest request, CancellationToken ct)
    {
        var warehouse = await FindAsync(id, ct);
        var code = request.Code.Trim().ToUpperInvariant();
        await EnsureCodeFreeAsync(code, id, ct);

        if (warehouse.IsDefault && !request.IsDefault)
            throw new BusinessRuleException("To change the default, mark a different warehouse as default.");

        if (warehouse.IsActive && !request.IsActive &&
            await db.StockLevels.AnyAsync(s => s.WarehouseId == id && s.Quantity != 0, ct))
            throw new BusinessRuleException("This warehouse still holds stock. Transfer it out before deactivating.");

        if (!warehouse.IsActive && request.IsActive)
            await limits.EnsureCanAddAsync(LimitedResource.Warehouses, ct);

        warehouse.Code = code;
        warehouse.Name = request.Name.Trim();
        warehouse.Address = request.Address?.Trim();
        warehouse.IsActive = request.IsActive;

        await SaveWithDefaultAsync(warehouse, request.IsDefault && !warehouse.IsDefault, ct);
        return ToDto(warehouse);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var warehouse = await FindAsync(id, ct);
        if (warehouse.IsDefault)
            throw new BusinessRuleException("The default warehouse can't be deleted.");
        if (await db.StockMovements.AnyAsync(m => m.WarehouseId == id, ct))
            throw new BusinessRuleException("This warehouse has stock history. Deactivate it instead.");

        db.Warehouses.Remove(warehouse);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Saves, and if requested makes this the only default warehouse. The old default is cleared
    /// first, in the same transaction, because the database allows only one default per company.
    /// </summary>
    private async Task SaveWithDefaultAsync(Warehouse warehouse, bool makeDefault, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            if (makeDefault)
            {
                await db.Warehouses
                    .Where(w => w.IsDefault && w.Id != warehouse.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(w => w.IsDefault, false), ct);
                warehouse.IsDefault = true;
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException("A warehouse with this code already exists, or another default was set at the same moment. Try again.");
        }
    }

    private async Task<Warehouse> FindAsync(Guid id, CancellationToken ct) =>
        await db.Warehouses.FirstOrDefaultAsync(w => w.Id == id, ct)
        ?? throw new NotFoundException("Warehouse not found.");

    private async Task EnsureCodeFreeAsync(string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Warehouses.AnyAsync(w => w.Code == code && w.Id != exceptId, ct))
            throw new ConflictException($"Warehouse code '{code}' is already in use.");
    }

    private static WarehouseDto ToDto(Warehouse w) => new(w.Id, w.Code, w.Name, w.Address, w.IsDefault, w.IsActive);
}

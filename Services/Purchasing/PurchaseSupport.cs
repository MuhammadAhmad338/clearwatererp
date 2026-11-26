using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Purchasing;

/// <summary>Line amounts, rounded to 2 decimals per line so totals always add up to what is printed.</summary>
public readonly record struct LineAmounts(decimal Gross, decimal Discount, decimal Net, decimal Tax, decimal Total)
{
    public static LineAmounts Of(decimal quantity, decimal unitCost, decimal discountPercent, decimal taxPercent)
    {
        var gross = Round(quantity * unitCost);
        var discount = Round(gross * discountPercent / 100);
        var net = gross - discount;
        var tax = Round(net * taxPercent / 100);
        return new LineAmounts(gross, discount, net, tax, net + tax);
    }

    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

/// <summary>Checks shared by purchase orders, bills and returns.</summary>
public sealed class PurchaseSupport(AppDbContext db)
{
    public async Task<Party> ActiveSupplierAsync(Guid supplierId, CancellationToken ct)
    {
        // A supplier referenced in a request body that doesn't exist is a bad request (400), not a missing page.
        var supplier = await db.Parties.FirstOrDefaultAsync(p => p.Id == supplierId && p.Type == PartyType.Supplier, ct)
                       ?? throw new BusinessRuleException("Supplier not found.");
        if (!supplier.IsActive)
            throw new BusinessRuleException($"Supplier '{supplier.Name}' is inactive.");
        return supplier;
    }

    public async Task<Warehouse> ActiveWarehouseAsync(Guid warehouseId, CancellationToken ct)
    {
        var warehouse = await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == warehouseId, ct)
                        ?? throw new BusinessRuleException("Warehouse not found.");
        if (!warehouse.IsActive)
            throw new BusinessRuleException($"Warehouse '{warehouse.Name}' is inactive.");
        return warehouse;
    }

    /// <summary>Every product must exist in this company, be active, and use whole numbers if its unit requires it.</summary>
    public async Task<Dictionary<Guid, Product>> ValidProductsAsync(IEnumerable<PurchaseLineRequest> lines, CancellationToken ct)
    {
        var list = lines.ToList();
        var ids = list.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Include(p => p.Unit)
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        foreach (var line in list)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
                throw new BusinessRuleException($"Product {line.ProductId} not found.");
            if (!product.IsActive)
                throw new BusinessRuleException($"'{product.Name}' is inactive.");
            CheckWholeNumber(product, line.Quantity);
        }
        return products;
    }

    public static void CheckWholeNumber(Product product, decimal quantity)
    {
        if (!product.Unit.AllowsDecimals && quantity != decimal.Truncate(quantity))
            throw new BusinessRuleException($"'{product.Name}' is counted in {product.Unit.Name}; use whole numbers.");
    }

    public Task<string?> UserNameAsync(Guid? userId, CancellationToken ct) =>
        db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync(ct);

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Sales;

/// <summary>A change to a sales order line's delivered and/or invoiced quantity (signed).</summary>
public readonly record struct OrderLineChange(Guid OrderLineId, decimal Delivered, decimal Invoiced);

/// <summary>Checks and bookkeeping shared by sales orders, challans, invoices and returns.</summary>
public sealed class SalesSupport(AppDbContext db, ICurrentUser currentUser)
{
    public const string OrdersTable = "sales_orders";

    public async Task<Party> ActiveCustomerAsync(Guid customerId, CancellationToken ct)
    {
        // A customer referenced in a request body that doesn't exist is a bad request (400), not a missing page.
        var customer = await db.Parties.FirstOrDefaultAsync(p => p.Id == customerId && p.Type == PartyType.Customer, ct)
                       ?? throw new BusinessRuleException("Customer not found.");
        if (!customer.IsActive)
            throw new BusinessRuleException($"Customer '{customer.Name}' is inactive.");
        return customer;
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
    public async Task<Dictionary<Guid, Product>> ValidProductsAsync(IEnumerable<(Guid ProductId, decimal Quantity)> lines, CancellationToken ct)
    {
        var list = lines.ToList();
        var ids = list.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Include(p => p.Unit)
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        foreach (var (productId, quantity) in list)
        {
            if (!products.TryGetValue(productId, out var product))
                throw new BusinessRuleException($"Product {productId} not found.");
            if (!product.IsActive)
                throw new BusinessRuleException($"'{product.Name}' is inactive.");
            PurchaseSupport.CheckWholeNumber(product, quantity);
        }
        return products;
    }

    /// <summary>
    /// Blocks an invoice that would take the customer over their credit limit.
    /// The customer row is locked first, so two invoices posted at once can't both slip under the limit.
    /// </summary>
    public async Task CheckCreditLimitAsync(Party customer, decimal addedToBalance, CancellationToken ct)
    {
        if (customer.CreditLimit is not { } limit || addedToBalance <= 0)
            return;

        await db.LockRowAsync("parties", customer.Id, currentUser.TenantId!.Value, ct);
        var balance = await db.PartyLedgerEntries.Where(e => e.PartyId == customer.Id)
            .SumAsync(e => e.Debit - e.Credit, ct);

        if (balance + addedToBalance > limit)
            throw new BusinessRuleException(
                $"This invoice would take '{customer.Name}' to {balance + addedToBalance:N2}, over their credit limit of {limit:N2} " +
                $"(they owe {balance:N2} now). Collect a payment first or raise the limit.");
    }

    /// <summary>
    /// Applies delivered/invoiced quantity changes to a sales order and refreshes its status.
    /// Locks the order so two challans can't both deliver the last pending pieces.
    /// </summary>
    public async Task ApplyToOrderAsync(Guid orderId, IReadOnlyCollection<OrderLineChange> changes, CancellationToken ct)
    {
        if (changes.Count == 0) return;

        await db.LockRowAsync(OrdersTable, orderId, currentUser.TenantId!.Value, ct);
        var order = await db.SalesOrders.Include(o => o.Lines).ThenInclude(l => l.Product).ThenInclude(p => p.Unit)
            .FirstAsync(o => o.Id == orderId, ct);

        foreach (var group in changes.GroupBy(c => c.OrderLineId))
        {
            var line = order.Lines.FirstOrDefault(l => l.Id == group.Key)
                       ?? throw new BusinessRuleException($"Line {group.Key} is not on sales order {order.Number}.");
            var delivered = group.Sum(c => c.Delivered);
            var invoiced = group.Sum(c => c.Invoiced);
            var unit = line.Product.Unit.Symbol;

            if (delivered > 0)
            {
                if (order.Status is not (SalesOrderStatus.Confirmed or SalesOrderStatus.PartiallyDelivered))
                    throw new BusinessRuleException($"Sales order {order.Number} is {order.Status}, so goods can't be delivered against it.");
                var pending = line.Quantity - line.DeliveredQuantity;
                if (delivered > pending)
                    throw new BusinessRuleException(
                        $"Only {pending:0.###} {unit} of '{line.Product.Name}' is still pending delivery on {order.Number}.");
            }
            if (invoiced > 0)
            {
                if (order.Status is SalesOrderStatus.Draft or SalesOrderStatus.Cancelled)
                    throw new BusinessRuleException($"Sales order {order.Number} is {order.Status}, so nothing can be invoiced against it.");
                var notInvoiced = line.Quantity - line.InvoicedQuantity;
                if (invoiced > notInvoiced)
                    throw new BusinessRuleException(
                        $"Only {notInvoiced:0.###} {unit} of '{line.Product.Name}' is left to invoice on {order.Number}.");
            }

            line.DeliveredQuantity = Math.Max(0, line.DeliveredQuantity + delivered);
            line.InvoicedQuantity = Math.Max(0, line.InvoicedQuantity + invoiced);
        }

        RefreshStatus(order);
    }

    /// <summary>Confirmed → PartiallyDelivered → Delivered, following the delivered quantities (and back, when documents are voided).</summary>
    public static void RefreshStatus(SalesOrder order)
    {
        if (order.Status is not (SalesOrderStatus.Confirmed or SalesOrderStatus.PartiallyDelivered or SalesOrderStatus.Delivered))
            return;

        order.Status = order.Lines.All(l => l.DeliveredQuantity >= l.Quantity) ? SalesOrderStatus.Delivered
            : order.Lines.Any(l => l.DeliveredQuantity > 0) ? SalesOrderStatus.PartiallyDelivered
            : SalesOrderStatus.Confirmed;
    }

    public Task<string?> UserNameAsync(Guid? userId, CancellationToken ct) =>
        db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync(ct);

    /// <summary>Cost of n units, rounded like every other amount.</summary>
    public static decimal CostOf(decimal quantity, decimal unitCost) => LineAmounts.Round(quantity * unitCost);

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

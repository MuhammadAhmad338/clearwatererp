using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Parties;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Purchasing;

/// <summary>
/// Purchase orders: Draft → Open (approved) → PartiallyReceived → Received.
/// A partly received order can be Closed; an order with nothing received can be Cancelled.
/// Orders never change stock or balances. Goods arrive through purchase bills.
/// </summary>
public sealed class PurchaseOrderService(
    AppDbContext db,
    PurchaseSupport support,
    PurchaseBillService bills,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    private const string OrdersTable = "purchase_orders";

    public async Task<PurchaseOrderDto> CreateAsync(SavePurchaseOrderRequest request, CancellationToken ct)
    {
        var order = await db.InTransactionAsync(async () =>
        {
            var order = new PurchaseOrder { Number = "", CreatedByUserId = currentUser.UserId };
            await ApplyAsync(order, request, ct);
            order.Number = await numbering.NextAsync(DocumentSeries.PurchaseOrder, ct);
            db.PurchaseOrders.Add(order);
            await db.SaveChangesAsync(ct);
            return order;
        }, ct);

        return await GetAsync(order.Id, ct);
    }

    /// <summary>Drafts only. Replaces the header and all lines.</summary>
    public async Task<PurchaseOrderDto> UpdateAsync(Guid id, SavePurchaseOrderRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            if (order.Status != PurchaseOrderStatus.Draft)
                throw new BusinessRuleException($"Purchase order {order.Number} is {order.Status} and can no longer be edited.");

            db.PurchaseOrderLines.RemoveRange(order.Lines);
            order.Lines = [];
            await ApplyAsync(order, request, ct);
            // New lines already carry an id, so EF would assume they exist; mark them as new explicitly.
            db.PurchaseOrderLines.AddRange(order.Lines);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Draft → Open. After this, bills can receive goods against it.</summary>
    public Task<PurchaseOrderDto> ApproveAsync(Guid id, CancellationToken ct) =>
        ChangeStatusAsync(id, order =>
        {
            if (order.Status != PurchaseOrderStatus.Draft)
                throw new BusinessRuleException($"Only draft orders can be approved; {order.Number} is {order.Status}.");
            order.Status = PurchaseOrderStatus.Open;
        }, ct);

    /// <summary>For orders with nothing received yet.</summary>
    public Task<PurchaseOrderDto> CancelAsync(Guid id, CancellationToken ct) =>
        ChangeStatusAsync(id, order =>
        {
            if (order.Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Open))
                throw new BusinessRuleException(order.Status == PurchaseOrderStatus.PartiallyReceived
                    ? $"{order.Number} has goods received. Close it instead."
                    : $"{order.Number} is {order.Status} and can't be cancelled.");
            order.Status = PurchaseOrderStatus.Cancelled;
        }, ct);

    /// <summary>For partly received orders whose remaining goods won't come.</summary>
    public Task<PurchaseOrderDto> CloseAsync(Guid id, CancellationToken ct) =>
        ChangeStatusAsync(id, order =>
        {
            if (order.Status != PurchaseOrderStatus.PartiallyReceived)
                throw new BusinessRuleException(order.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Open
                    ? $"Nothing has been received on {order.Number}. Cancel it instead."
                    : $"{order.Number} is {order.Status} and can't be closed.");
            order.Status = PurchaseOrderStatus.Closed;
        }, ct);

    /// <summary>Creates a DRAFT bill for everything still outstanding on the order, ready to check and post.</summary>
    public async Task<PurchaseBillDto> CreateBillAsync(Guid id, CancellationToken ct)
    {
        var order = await db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct)
                    ?? throw new NotFoundException("Purchase order not found.");
        if (order.Status is not (PurchaseOrderStatus.Open or PurchaseOrderStatus.PartiallyReceived))
            throw new BusinessRuleException($"Purchase order {order.Number} is {order.Status}, so goods can't be received against it.");

        var lines = order.Lines
            .Where(l => l.Quantity > l.ReceivedQuantity)
            .OrderBy(l => l.LineNumber)
            .Select(l => new PurchaseLineRequest(l.ProductId, l.Quantity - l.ReceivedQuantity, l.UnitCost, l.DiscountPercent, l.TaxPercent, l.Id))
            .ToList();
        if (lines.Count == 0)
            throw new BusinessRuleException($"Everything on {order.Number} has been received.");

        return await bills.CreateAsync(new SavePurchaseBillRequest(
            order.SupplierId, order.WarehouseId, order.Id, null, null, null, null, lines), ct);
    }

    public async Task<PagedResult<PurchaseOrderSummaryDto>> ListAsync(PurchaseOrderQuery query, CancellationToken ct)
    {
        var orders = db.PurchaseOrders.AsNoTracking();
        if (query.Status is { } status) orders = orders.Where(o => o.Status == status);
        if (query.SupplierId is { } supplierId) orders = orders.Where(o => o.SupplierId == supplierId);
        if (query.From is { } from) orders = orders.Where(o => o.OrderDate >= from);
        if (query.To is { } to) orders = orders.Where(o => o.OrderDate <= to);
        if (Search.Pattern(query.Search) is { } pattern)
            orders = orders.Where(o =>
                EF.Functions.ILike(o.Number, pattern, Search.Escape) ||
                EF.Functions.ILike(o.Supplier.Name, pattern, Search.Escape));

        var total = await orders.CountAsync(ct);
        var items = await orders
            .OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Number)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(o => new PurchaseOrderSummaryDto(
                o.Id, o.Number, o.Status, o.SupplierId, o.Supplier.Code, o.Supplier.Name, o.Warehouse.Name,
                o.OrderDate, o.ExpectedDate, o.Total, o.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<PurchaseOrderSummaryDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<PurchaseOrderDto> GetAsync(Guid id, CancellationToken ct)
    {
        var o = await db.PurchaseOrders.AsNoTracking()
                    .Include(x => x.Supplier).Include(x => x.Warehouse)
                    .Include(x => x.Lines).ThenInclude(l => l.Product).ThenInclude(p => p.Unit)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Purchase order not found.");

        return new PurchaseOrderDto(
            o.Id, o.Number, o.Status, o.SupplierId, o.Supplier.Code, o.Supplier.Name,
            o.WarehouseId, o.Warehouse.Name, o.OrderDate, o.ExpectedDate, o.Notes,
            o.SubTotal, o.DiscountTotal, o.TaxTotal, o.Total,
            await support.UserNameAsync(o.CreatedByUserId, ct), o.CreatedAt,
            o.Lines.OrderBy(l => l.LineNumber).Select(l => new PurchaseOrderLineDto(
                l.Id, l.LineNumber, l.ProductId, l.Product.Sku, l.Product.Name, l.Product.Unit.Symbol,
                l.Quantity, l.ReceivedQuantity, Math.Max(0, l.Quantity - l.ReceivedQuantity),
                l.UnitCost, l.DiscountPercent, l.TaxPercent, l.LineTotal)).ToList());
    }

    /// <summary>Sets Open / PartiallyReceived / Received from the received quantities. Closed and Cancelled stay as they are.</summary>
    internal static void RefreshStatus(PurchaseOrder order)
    {
        if (order.Status is not (PurchaseOrderStatus.Open or PurchaseOrderStatus.PartiallyReceived or PurchaseOrderStatus.Received))
            return;

        order.Status = order.Lines.All(l => l.ReceivedQuantity >= l.Quantity) ? PurchaseOrderStatus.Received
            : order.Lines.Any(l => l.ReceivedQuantity > 0) ? PurchaseOrderStatus.PartiallyReceived
            : PurchaseOrderStatus.Open;
    }

    private async Task<PurchaseOrderDto> ChangeStatusAsync(Guid id, Action<PurchaseOrder> change, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            change(order);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return await GetAsync(id, ct);
    }

    private async Task ApplyAsync(PurchaseOrder order, SavePurchaseOrderRequest request, CancellationToken ct)
    {
        var supplier = await support.ActiveSupplierAsync(request.SupplierId, ct);
        await support.ActiveWarehouseAsync(request.WarehouseId, ct);
        await support.ValidProductsAsync(request.Lines, ct);

        order.SupplierId = supplier.Id;
        order.WarehouseId = request.WarehouseId;
        order.OrderDate = request.OrderDate ?? PartyLedgerService.Today;
        order.ExpectedDate = request.ExpectedDate;
        if (order.ExpectedDate < order.OrderDate)
            throw new BusinessRuleException("Expected date can't be before the order date.");
        order.Notes = PurchaseSupport.Clean(request.Notes);

        var number = 1;
        var all = new List<LineAmounts>();
        foreach (var l in request.Lines)
        {
            var amounts = LineAmounts.Of(l.Quantity, l.UnitCost, l.DiscountPercent, l.TaxPercent);
            all.Add(amounts);
            order.Lines.Add(new PurchaseOrderLine
            {
                LineNumber = number++,
                ProductId = l.ProductId,
                Quantity = l.Quantity,
                UnitCost = l.UnitCost,
                DiscountPercent = l.DiscountPercent,
                TaxPercent = l.TaxPercent,
                LineTotal = amounts.Total,
            });
        }

        order.SubTotal = all.Sum(a => a.Gross);
        order.DiscountTotal = all.Sum(a => a.Discount);
        order.TaxTotal = all.Sum(a => a.Tax);
        order.Total = all.Sum(a => a.Total);
    }

    private async Task<PurchaseOrder> LockAndLoadAsync(Guid id, CancellationToken ct)
    {
        await db.LockRowAsync(OrdersTable, id, currentUser.TenantId ?? throw new UnauthorizedException("Not signed in."), ct);
        return await db.PurchaseOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct)
               ?? throw new NotFoundException("Purchase order not found.");
    }
}

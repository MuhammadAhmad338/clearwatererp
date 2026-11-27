using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Parties;
using ClearwaterERP.Api.Services.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Sales;

/// <summary>
/// Sales orders: Draft → Confirmed → PartiallyDelivered → Delivered.
/// A partly delivered order can be Closed; an order with nothing delivered or invoiced can be Cancelled.
/// Orders never change stock or balances. Goods go out on challans (or invoices); money is billed on invoices.
/// </summary>
public sealed class SalesOrderService(
    AppDbContext db,
    SalesSupport support,
    DeliveryChallanService challans,
    SalesInvoiceService invoices,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    public async Task<SalesOrderDto> CreateAsync(SaveSalesOrderRequest request, CancellationToken ct)
    {
        var order = await db.InTransactionAsync(async () =>
        {
            var order = new SalesOrder { Number = "", CreatedByUserId = currentUser.UserId };
            await ApplyAsync(order, request, ct);
            order.Number = await numbering.NextAsync(DocumentSeries.SalesOrder, ct);
            db.SalesOrders.Add(order);
            await db.SaveChangesAsync(ct);
            return order;
        }, ct);

        return await GetAsync(order.Id, ct);
    }

    /// <summary>Drafts only. Replaces the header and all lines.</summary>
    public async Task<SalesOrderDto> UpdateAsync(Guid id, SaveSalesOrderRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            if (order.Status != SalesOrderStatus.Draft)
                throw new BusinessRuleException($"Sales order {order.Number} is {order.Status} and can no longer be edited.");

            db.SalesOrderLines.RemoveRange(order.Lines);
            order.Lines = [];
            await ApplyAsync(order, request, ct);
            // New lines already carry an id, so EF would assume they exist; mark them as new explicitly.
            db.SalesOrderLines.AddRange(order.Lines);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Draft → Confirmed. After this, goods can be delivered and invoiced against it.</summary>
    public Task<SalesOrderDto> ConfirmAsync(Guid id, CancellationToken ct) =>
        ChangeStatusAsync(id, order =>
        {
            if (order.Status != SalesOrderStatus.Draft)
                throw new BusinessRuleException($"Only draft orders can be confirmed; {order.Number} is {order.Status}.");
            order.Status = SalesOrderStatus.Confirmed;
        }, ct);

    /// <summary>For orders with nothing delivered or invoiced yet.</summary>
    public Task<SalesOrderDto> CancelAsync(Guid id, CancellationToken ct) =>
        ChangeStatusAsync(id, order =>
        {
            if (order.Lines.Any(l => l.DeliveredQuantity > 0 || l.InvoicedQuantity > 0))
                throw new BusinessRuleException($"{order.Number} has deliveries or invoices against it. Close it instead.");
            if (order.Status is not (SalesOrderStatus.Draft or SalesOrderStatus.Confirmed))
                throw new BusinessRuleException($"{order.Number} is {order.Status} and can't be cancelled.");
            order.Status = SalesOrderStatus.Cancelled;
        }, ct);

    /// <summary>Partly delivered and the rest won't go. Delivered-but-uninvoiced goods can still be invoiced.</summary>
    public Task<SalesOrderDto> CloseAsync(Guid id, CancellationToken ct) =>
        ChangeStatusAsync(id, order =>
        {
            if (order.Status != SalesOrderStatus.PartiallyDelivered)
                throw new BusinessRuleException(order.Status == SalesOrderStatus.Confirmed
                    ? $"Nothing has been delivered on {order.Number}. Cancel it instead."
                    : $"{order.Number} is {order.Status} and can't be closed.");
            order.Status = SalesOrderStatus.Closed;
        }, ct);

    /// <summary>Creates a draft challan for everything still pending delivery. Adjust quantities (e.g. 25 of 100), then post it.</summary>
    public async Task<DeliveryChallanDto> CreateChallanAsync(Guid id, CancellationToken ct)
    {
        var order = await LoadForFollowUpAsync(id, ct);
        var lines = order.Lines.OrderBy(l => l.LineNumber)
            .Where(l => l.Product.Type == ProductType.Stock && l.Quantity > l.DeliveredQuantity)
            .Select(l => new ChallanLineRequest(l.ProductId, l.Quantity - l.DeliveredQuantity, l.Id))
            .ToList();
        if (lines.Count == 0)
            throw new BusinessRuleException($"Nothing is pending delivery on {order.Number}.");

        return await challans.CreateAsync(new SaveDeliveryChallanRequest(
            order.CustomerId, order.WarehouseId, order.Id, null, null, null, null, null, lines), ct);
    }

    /// <summary>
    /// Creates a draft invoice that delivers and bills everything still pending delivery (no challan).
    /// To bill goods already sent on challans, use POST /api/sales/challans/{id}/invoice instead.
    /// </summary>
    public async Task<SalesInvoiceDto> CreateInvoiceAsync(Guid id, CancellationToken ct)
    {
        var order = await LoadForFollowUpAsync(id, ct);
        var lines = order.Lines.OrderBy(l => l.LineNumber)
            .Where(l => l.Quantity > l.DeliveredQuantity && l.Quantity > l.InvoicedQuantity)
            .Select(l => new SalesLineRequest(l.ProductId,
                Math.Min(l.Quantity - l.DeliveredQuantity, l.Quantity - l.InvoicedQuantity),
                l.UnitPrice, l.DiscountPercent, l.TaxPercent, SalesOrderLineId: l.Id))
            .ToList();
        if (lines.Count == 0)
            throw new BusinessRuleException(
                $"Nothing is pending delivery on {order.Number}. Bill delivered goods from their challans.");

        return await invoices.CreateAsync(new SaveSalesInvoiceRequest(
            order.CustomerId, order.WarehouseId, order.Id, null, null, order.CustomerReference, null, lines,
            order.WithholdingTaxPercent, order.RetentionPercent), ct);
    }

    public async Task<PagedResult<SalesOrderSummaryDto>> ListAsync(SalesOrderQuery query, CancellationToken ct)
    {
        var orders = db.SalesOrders.AsNoTracking();
        if (query.Status is { } status) orders = orders.Where(o => o.Status == status);
        if (query.CustomerId is { } customerId) orders = orders.Where(o => o.CustomerId == customerId);
        if (query.From is { } from) orders = orders.Where(o => o.OrderDate >= from);
        if (query.To is { } to) orders = orders.Where(o => o.OrderDate <= to);
        if (Search.Pattern(query.Search) is { } pattern)
            orders = orders.Where(o =>
                EF.Functions.ILike(o.Number, pattern, Search.Escape) ||
                EF.Functions.ILike(o.CustomerReference!, pattern, Search.Escape) ||
                EF.Functions.ILike(o.Customer.Name, pattern, Search.Escape));

        var total = await orders.CountAsync(ct);
        var items = await orders
            .OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Number)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(o => new SalesOrderSummaryDto(
                o.Id, o.Number, o.Status, o.CustomerId, o.Customer.Code, o.Customer.Name, o.Warehouse.Name,
                o.OrderDate, o.DeliveryDate, o.CustomerReference, o.Total,
                o.Lines.Sum(l => l.Quantity), o.Lines.Sum(l => l.DeliveredQuantity), o.Lines.Sum(l => l.InvoicedQuantity),
                o.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<SalesOrderSummaryDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<SalesOrderDto> GetAsync(Guid id, CancellationToken ct)
    {
        var o = await db.SalesOrders.AsNoTracking()
                    .Include(x => x.Customer).Include(x => x.Warehouse)
                    .Include(x => x.Lines).ThenInclude(l => l.Product).ThenInclude(p => p.Unit)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Sales order not found.");

        return new SalesOrderDto(
            o.Id, o.Number, o.Status, o.CustomerId, o.Customer.Code, o.Customer.Name,
            o.WarehouseId, o.Warehouse.Name, o.OrderDate, o.DeliveryDate, o.CustomerReference, o.Notes,
            o.WithholdingTaxPercent, o.RetentionPercent,
            o.SubTotal, o.DiscountTotal, o.TaxTotal, o.Total,
            await support.UserNameAsync(o.CreatedByUserId, ct), o.CreatedAt,
            o.Lines.OrderBy(l => l.LineNumber).Select(l => new SalesOrderLineDto(
                l.Id, l.LineNumber, l.ProductId, l.Product.Sku, l.Product.Name, l.Product.Unit.Symbol,
                l.Quantity, l.DeliveredQuantity, l.InvoicedQuantity,
                Math.Max(0, l.Quantity - l.DeliveredQuantity),
                Math.Max(0, l.DeliveredQuantity - l.InvoicedQuantity),
                l.UnitPrice, l.DiscountPercent, l.TaxPercent, l.LineTotal)).ToList());
    }

    // ---------- internals ----------

    private async Task ApplyAsync(SalesOrder order, SaveSalesOrderRequest request, CancellationToken ct)
    {
        var customer = await support.ActiveCustomerAsync(request.CustomerId, ct);
        await support.ActiveWarehouseAsync(request.WarehouseId, ct);
        await support.ValidProductsAsync(request.Lines.Select(l => (l.ProductId, l.Quantity)), ct);

        order.CustomerId = customer.Id;
        order.WarehouseId = request.WarehouseId;
        order.OrderDate = request.OrderDate ?? PartyLedgerService.Today;
        order.DeliveryDate = request.DeliveryDate;
        if (order.DeliveryDate < order.OrderDate)
            throw new BusinessRuleException("Delivery date can't be before the order date.");
        order.CustomerReference = SalesSupport.Clean(request.CustomerReference);
        order.Notes = SalesSupport.Clean(request.Notes);
        order.WithholdingTaxPercent = request.WithholdingTaxPercent;
        order.RetentionPercent = request.RetentionPercent;

        var number = 1;
        var all = new List<LineAmounts>();
        foreach (var l in request.Lines)
        {
            var amounts = LineAmounts.Of(l.Quantity, l.UnitPrice, l.DiscountPercent, l.TaxPercent);
            all.Add(amounts);
            order.Lines.Add(new SalesOrderLine
            {
                LineNumber = number++,
                ProductId = l.ProductId,
                Quantity = l.Quantity,
                UnitPrice = l.UnitPrice,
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

    private async Task<SalesOrder> LoadForFollowUpAsync(Guid id, CancellationToken ct)
    {
        var order = await db.SalesOrders.AsNoTracking()
                        .Include(o => o.Lines).ThenInclude(l => l.Product)
                        .FirstOrDefaultAsync(o => o.Id == id, ct)
                    ?? throw new NotFoundException("Sales order not found.");
        if (order.Status is not (SalesOrderStatus.Confirmed or SalesOrderStatus.PartiallyDelivered))
            throw new BusinessRuleException($"Sales order {order.Number} is {order.Status}. Confirm it first, or it has nothing left to deliver.");
        return order;
    }

    private async Task<SalesOrderDto> ChangeStatusAsync(Guid id, Action<SalesOrder> change, CancellationToken ct)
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

    private async Task<SalesOrder> LockAndLoadAsync(Guid id, CancellationToken ct)
    {
        await db.LockRowAsync(SalesSupport.OrdersTable, id, currentUser.TenantId ?? throw new UnauthorizedException("Not signed in."), ct);
        return await db.SalesOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct)
               ?? throw new NotFoundException("Sales order not found.");
    }
}

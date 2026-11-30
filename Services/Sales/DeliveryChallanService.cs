using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Parties;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Sales;

/// <summary>
/// Delivery challans / gate passes. A draft changes nothing. Posting, in one transaction:
/// 1. gives it the next DC- number,
/// 2. takes the goods out of the warehouse at their current average cost,
/// 3. counts them as delivered on the linked sales order.
/// Challans carry no prices and never touch the customer's balance; an invoice bills them later.
/// Voiding reverses 2 and 3, and is only allowed while nothing on the challan has been invoiced.
/// </summary>
public sealed class DeliveryChallanService(
    AppDbContext db,
    SalesSupport support,
    StockService stock,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    public const string ChallanReference = "DeliveryChallan";
    public const string ChallansTable = "delivery_challans";

    public async Task<DeliveryChallanDto> CreateAsync(SaveDeliveryChallanRequest request, CancellationToken ct)
    {
        var id = await db.InTransactionAsync(async () =>
        {
            var challan = new DeliveryChallan { CreatedByUserId = currentUser.UserId };
            await ApplyAsync(challan, request, ct);
            db.DeliveryChallans.Add(challan);
            await db.SaveChangesAsync(ct);

            if (request.Post) await PostInTransactionAsync(challan.Id, ct);
            return challan.Id;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Drafts only. Replaces the header and all lines.</summary>
    public async Task<DeliveryChallanDto> UpdateAsync(Guid id, SaveDeliveryChallanRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var challan = await LockAndLoadAsync(id, ct);
            EnsureDraft(challan, "edited");

            db.DeliveryChallanLines.RemoveRange(challan.Lines);
            challan.Lines = [];
            await ApplyAsync(challan, request, ct);
            db.DeliveryChallanLines.AddRange(challan.Lines);
            await db.SaveChangesAsync(ct);

            if (request.Post) await PostInTransactionAsync(challan.Id, ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var challan = await LockAndLoadAsync(id, ct);
            EnsureDraft(challan, "deleted");
            db.DeliveryChallans.Remove(challan);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
    }

    public async Task<DeliveryChallanDto> PostAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () => { await PostInTransactionAsync(id, ct); return true; }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<DeliveryChallanDto> VoidAsync(Guid id, VoidSalesDocumentRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var challan = await LockAndLoadAsync(id, ct);
            if (challan.Status != SalesDocumentStatus.Posted)
                throw new BusinessRuleException(challan.Status == SalesDocumentStatus.Voided
                    ? $"Challan {challan.Number} is already void."
                    : "Only posted challans can be voided. Delete the draft instead.");
            if (challan.Lines.Any(l => l.InvoicedQuantity > 0))
                throw new BusinessRuleException($"Challan {challan.Number} has been invoiced. Void the invoice first.");

            var reason = request.Reason.Trim();

            if (challan.SalesOrderId is { } orderId)
                await support.ApplyToOrderAsync(orderId, OrderChanges(challan, -1), ct);

            await stock.ApplyAsync(
                challan.Lines.Select(l => new StockChange(l.ProductId, challan.WarehouseId, l.Quantity, StockMovementType.DeliveryVoid, l.UnitCost)).ToList(),
                ChallanReference, challan.Id, $"Void {challan.Number}: {reason}", ct);

            challan.Status = SalesDocumentStatus.Voided;
            challan.VoidedAt = DateTime.UtcNow;
            challan.VoidReason = reason;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Lines of posted challans not yet fully invoiced, ready to put on an invoice.</summary>
    public async Task<List<SalesLineRequest>> UninvoicedLinesAsync(Guid id, CancellationToken ct)
    {
        var challan = await db.DeliveryChallans.AsNoTracking().Include(c => c.Lines)
                          .FirstOrDefaultAsync(c => c.Id == id, ct)
                      ?? throw new NotFoundException("Delivery challan not found.");
        if (challan.Status != SalesDocumentStatus.Posted)
            throw new BusinessRuleException("Only posted challans can be invoiced.");

        // Price from the order line when there is one, otherwise the product's sale price.
        var orderLineIds = challan.Lines.Where(l => l.SalesOrderLineId != null).Select(l => l.SalesOrderLineId!.Value).ToList();
        var orderLines = await db.SalesOrderLines.AsNoTracking().Where(l => orderLineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        var productIds = challan.Lines.Select(l => l.ProductId).Distinct().ToList();
        var prices = await db.Products.AsNoTracking().Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.SalePrice, ct);

        var lines = challan.Lines.OrderBy(l => l.LineNumber)
            .Where(l => l.Quantity > l.InvoicedQuantity)
            .Select(l =>
            {
                var orderLine = l.SalesOrderLineId is { } olId ? orderLines.GetValueOrDefault(olId) : null;
                return new SalesLineRequest(l.ProductId, l.Quantity - l.InvoicedQuantity,
                    orderLine?.UnitPrice ?? prices[l.ProductId],
                    orderLine?.DiscountPercent ?? 0, orderLine?.TaxPercent ?? 0,
                    DeliveryChallanLineId: l.Id);
            })
            .ToList();
        if (lines.Count == 0)
            throw new BusinessRuleException($"Everything on challan {challan.Number} has already been invoiced.");
        return lines;
    }

    public async Task<PagedResult<DeliveryChallanSummaryDto>> ListAsync(DeliveryChallanQuery query, CancellationToken ct)
    {
        var challans = db.DeliveryChallans.AsNoTracking();
        if (query.Status is { } status) challans = challans.Where(c => c.Status == status);
        if (query.CustomerId is { } customerId) challans = challans.Where(c => c.CustomerId == customerId);
        if (query.SalesOrderId is { } orderId) challans = challans.Where(c => c.SalesOrderId == orderId);
        if (query.UninvoicedOnly)
            challans = challans.Where(c => c.Status == SalesDocumentStatus.Posted && c.Lines.Any(l => l.InvoicedQuantity < l.Quantity));
        if (query.From is { } from) challans = challans.Where(c => c.ChallanDate >= from);
        if (query.To is { } to) challans = challans.Where(c => c.ChallanDate <= to);
        if (Search.Pattern(query.Search) is { } pattern)
            challans = challans.Where(c =>
                EF.Functions.ILike(c.Number!, pattern, Search.Escape) ||
                EF.Functions.ILike(c.VehicleNumber!, pattern, Search.Escape) ||
                EF.Functions.ILike(c.Customer.Name, pattern, Search.Escape));

        var total = await challans.CountAsync(ct);
        var items = await challans
            .OrderByDescending(c => c.ChallanDate).ThenByDescending(c => c.CreatedAt)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(c => new DeliveryChallanSummaryDto(
                c.Id, c.Number, c.Status, c.CustomerId, c.Customer.Code, c.Customer.Name, c.Warehouse.Name,
                c.SalesOrder != null ? c.SalesOrder.Number : null, c.ChallanDate, c.VehicleNumber,
                c.Lines.Sum(l => l.Quantity), c.Lines.Sum(l => l.InvoicedQuantity), c.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<DeliveryChallanSummaryDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<DeliveryChallanDto> GetAsync(Guid id, CancellationToken ct)
    {
        var c = await db.DeliveryChallans.AsNoTracking()
                    .Include(x => x.Customer).Include(x => x.Warehouse).Include(x => x.SalesOrder)
                    .Include(x => x.Lines).ThenInclude(l => l.Product).ThenInclude(p => p.Unit)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Delivery challan not found.");

        return new DeliveryChallanDto(
            c.Id, c.Number, c.Status, c.CustomerId, c.Customer.Code, c.Customer.Name,
            c.WarehouseId, c.Warehouse.Name, c.SalesOrderId, c.SalesOrder?.Number, c.SalesOrder?.CustomerReference,
            c.ChallanDate, c.VehicleNumber, c.DriverName, c.DeliveryAddress, c.Notes,
            c.PostedAt, c.VoidedAt, c.VoidReason,
            await support.UserNameAsync(c.CreatedByUserId, ct), c.CreatedAt,
            c.Lines.OrderBy(l => l.LineNumber).Select(l => new DeliveryChallanLineDto(
                l.Id, l.LineNumber, l.ProductId, l.Product.Sku, l.Product.Name, l.Product.Unit.Symbol,
                l.SalesOrderLineId, l.Quantity, l.InvoicedQuantity, l.Quantity - l.InvoicedQuantity, l.UnitCost)).ToList());
    }

    // ---------- internals ----------

    private async Task PostInTransactionAsync(Guid id, CancellationToken ct)
    {
        var challan = await LockAndLoadAsync(id, ct);
        if (challan.Status != SalesDocumentStatus.Draft)
            throw new BusinessRuleException($"Challan {challan.Number} is already {challan.Status.ToString().ToLower()}.");

        var customer = await support.ActiveCustomerAsync(challan.CustomerId, ct);
        challan.Number = await numbering.NextAsync(DocumentSeries.DeliveryChallan, ct);

        if (challan.SalesOrderId is { } orderId)
            await support.ApplyToOrderAsync(orderId, OrderChanges(challan, +1), ct);

        // Goods leave at today's average cost; the invoice that bills them uses the same cost for COGS.
        var productIds = challan.Lines.Select(l => l.ProductId).Distinct().ToList();
        var costs = await db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.CostPrice, ct);
        foreach (var line in challan.Lines) line.UnitCost = costs[line.ProductId];

        // Fails with "Not enough stock" when the godown doesn't have the pieces.
        await stock.ApplyAsync(
            challan.Lines.Select(l => new StockChange(l.ProductId, challan.WarehouseId, -l.Quantity, StockMovementType.Delivery, l.UnitCost)).ToList(),
            ChallanReference, challan.Id, $"{challan.Number} to {customer.Name}", ct);

        challan.Status = SalesDocumentStatus.Posted;
        challan.PostedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static List<OrderLineChange> OrderChanges(DeliveryChallan challan, int sign) =>
        challan.Lines.Where(l => l.SalesOrderLineId is not null)
            .Select(l => new OrderLineChange(l.SalesOrderLineId!.Value, sign * l.Quantity, 0))
            .ToList();

    private async Task ApplyAsync(DeliveryChallan challan, SaveDeliveryChallanRequest request, CancellationToken ct)
    {
        var customer = await support.ActiveCustomerAsync(request.CustomerId, ct);
        await support.ActiveWarehouseAsync(request.WarehouseId, ct);
        var products = await support.ValidProductsAsync(request.Lines.Select(l => (l.ProductId, l.Quantity)), ct);

        var service = request.Lines.Select(l => products[l.ProductId]).FirstOrDefault(p => p.Type != ProductType.Stock);
        if (service is not null)
            throw new BusinessRuleException($"'{service.Name}' is a service; challans are for goods only. Put it on the invoice.");

        if (request.SalesOrderId is { } orderId)
        {
            var order = await db.SalesOrders.AsNoTracking().Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == orderId, ct)
                        ?? throw new BusinessRuleException("Sales order not found.");
            if (order.CustomerId != customer.Id)
                throw new BusinessRuleException($"Sales order {order.Number} is for a different customer.");
            if (order.Status is not (SalesOrderStatus.Confirmed or SalesOrderStatus.PartiallyDelivered))
                throw new BusinessRuleException($"Sales order {order.Number} is {order.Status}, so goods can't be delivered against it.");

            foreach (var line in request.Lines.Where(l => l.SalesOrderLineId is not null))
            {
                var orderLine = order.Lines.FirstOrDefault(ol => ol.Id == line.SalesOrderLineId)
                                ?? throw new BusinessRuleException($"Line {line.SalesOrderLineId} is not on sales order {order.Number}.");
                if (orderLine.ProductId != line.ProductId)
                    throw new BusinessRuleException("A challan line must be for the same product as the order line it delivers.");
            }
        }
        else if (request.Lines.Any(l => l.SalesOrderLineId is not null))
        {
            throw new BusinessRuleException("salesOrderLineId needs salesOrderId on the challan.");
        }

        challan.CustomerId = customer.Id;
        challan.WarehouseId = request.WarehouseId;
        challan.SalesOrderId = request.SalesOrderId;
        challan.ChallanDate = request.ChallanDate ?? PartyLedgerService.Today;
        challan.VehicleNumber = SalesSupport.Clean(request.VehicleNumber)?.ToUpperInvariant();
        challan.DriverName = SalesSupport.Clean(request.DriverName);
        challan.DeliveryAddress = SalesSupport.Clean(request.DeliveryAddress) ?? customer.Address;
        challan.Notes = SalesSupport.Clean(request.Notes);

        var number = 1;
        foreach (var l in request.Lines)
        {
            challan.Lines.Add(new DeliveryChallanLine
            {
                LineNumber = number++,
                ProductId = l.ProductId,
                SalesOrderLineId = l.SalesOrderLineId,
                Quantity = l.Quantity,
            });
        }
    }

    private async Task<DeliveryChallan> LockAndLoadAsync(Guid id, CancellationToken ct)
    {
        await db.LockRowAsync(ChallansTable, id, currentUser.TenantId ?? throw new UnauthorizedException("Not signed in."), ct);
        return await db.DeliveryChallans.Include(c => c.Lines).FirstOrDefaultAsync(c => c.Id == id, ct)
               ?? throw new NotFoundException("Delivery challan not found.");
    }

    private static void EnsureDraft(DeliveryChallan challan, string action)
    {
        if (challan.Status != SalesDocumentStatus.Draft)
            throw new BusinessRuleException($"Challan {challan.Number} is {challan.Status.ToString().ToLower()} and can't be {action}. Void it instead.");
    }
}

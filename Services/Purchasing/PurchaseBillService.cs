using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Parties;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Purchasing;

/// <summary>
/// Purchase bills. A draft changes nothing. Posting, in one transaction:
/// 1. gives it the next BILL- number,
/// 2. brings stock lines into the warehouse,
/// 3. updates each stock product's cost price to the new weighted average,
/// 4. adds the total to what we owe the supplier,
/// 5. updates received quantities on the linked purchase order.
/// Voiding reverses 2, 4 and 5 (only while the stock is still on hand and nothing was returned).
/// </summary>
public sealed class PurchaseBillService(
    AppDbContext db,
    PurchaseSupport support,
    StockService stock,
    PartyLedgerService ledger,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    public const string BillReference = "PurchaseBill";
    private const string BillsTable = "purchase_bills";

    public async Task<PurchaseBillDto> CreateAsync(SavePurchaseBillRequest request, CancellationToken ct)
    {
        var id = await db.InTransactionAsync(async () =>
        {
            var bill = new PurchaseBill { CreatedByUserId = currentUser.UserId };
            await ApplyAsync(bill, request, ct);
            db.PurchaseBills.Add(bill);
            await db.SaveChangesAsync(ct);

            if (request.Post) await PostInTransactionAsync(bill.Id, ct);
            return bill.Id;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Drafts only. Replaces the header and all lines.</summary>
    public async Task<PurchaseBillDto> UpdateAsync(Guid id, SavePurchaseBillRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var bill = await LockAndLoadAsync(id, ct);
            EnsureDraft(bill, "edited");

            db.PurchaseBillLines.RemoveRange(bill.Lines);
            bill.Lines = [];
            await ApplyAsync(bill, request, ct);
            // New lines already carry an id, so EF would assume they exist; mark them as new explicitly.
            db.PurchaseBillLines.AddRange(bill.Lines);
            await db.SaveChangesAsync(ct);

            if (request.Post) await PostInTransactionAsync(bill.Id, ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Drafts only. Posted bills are voided instead, so their history stays.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var bill = await LockAndLoadAsync(id, ct);
            EnsureDraft(bill, "deleted");
            db.PurchaseBills.Remove(bill);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
    }

    public async Task<PurchaseBillDto> PostAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () => { await PostInTransactionAsync(id, ct); return true; }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<PurchaseBillDto> VoidAsync(Guid id, VoidPurchaseBillRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var bill = await LockAndLoadAsync(id, ct);
            if (bill.Status != PurchaseBillStatus.Posted)
                throw new BusinessRuleException(bill.Status == PurchaseBillStatus.Voided
                    ? $"Bill {bill.Number} is already void."
                    : "Only posted bills can be voided. Delete the draft instead.");
            if (await db.PurchaseReturns.AnyAsync(r => r.PurchaseBillId == id, ct))
                throw new BusinessRuleException($"Bill {bill.Number} has returns against it, so it can't be voided.");

            var supplier = await db.Parties.FirstAsync(p => p.Id == bill.SupplierId, ct);
            var reason = request.Reason.Trim();

            if (bill.PurchaseOrderId is { } orderId)
                await UpdateOrderReceiptsAsync(orderId, bill.Lines, -1, ct);

            var stockLines = await StockLinesAsync(bill.Lines, ct);
            if (stockLines.Count > 0)
            {
                // Fails with "Not enough stock" if some of the goods were already sold or moved.
                await stock.ApplyAsync(
                    stockLines.Select(l => new StockChange(l.ProductId, bill.WarehouseId, -l.Quantity, StockMovementType.PurchaseVoid, UnitCostOf(l))).ToList(),
                    BillReference, bill.Id, $"Void {bill.Number}: {reason}", ct);
            }

            if (bill.Total > 0)
                ledger.Post(supplier, LedgerEntryType.PurchaseBillVoid, -bill.Total, PartyLedgerService.Today,
                    BillReference, bill.Id, bill.Number, $"Void {bill.Number}: {reason}");

            bill.Status = PurchaseBillStatus.Voided;
            bill.VoidedAt = DateTime.UtcNow;
            bill.VoidReason = reason;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    public async Task<PagedResult<PurchaseBillSummaryDto>> ListAsync(PurchaseBillQuery query, CancellationToken ct)
    {
        var bills = db.PurchaseBills.AsNoTracking();
        if (query.Status is { } status) bills = bills.Where(b => b.Status == status);
        if (query.SupplierId is { } supplierId) bills = bills.Where(b => b.SupplierId == supplierId);
        if (query.PurchaseOrderId is { } orderId) bills = bills.Where(b => b.PurchaseOrderId == orderId);
        if (query.From is { } from) bills = bills.Where(b => b.BillDate >= from);
        if (query.To is { } to) bills = bills.Where(b => b.BillDate <= to);
        if (Search.Pattern(query.Search) is { } pattern)
            bills = bills.Where(b =>
                EF.Functions.ILike(b.Number!, pattern, Search.Escape) ||
                EF.Functions.ILike(b.SupplierInvoiceNumber!, pattern, Search.Escape) ||
                EF.Functions.ILike(b.Supplier.Name, pattern, Search.Escape));

        var total = await bills.CountAsync(ct);
        var items = await bills
            .OrderByDescending(b => b.BillDate).ThenByDescending(b => b.CreatedAt)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(b => new PurchaseBillSummaryDto(
                b.Id, b.Number, b.Status, b.SupplierId, b.Supplier.Code, b.Supplier.Name, b.Warehouse.Name,
                b.BillDate, b.DueDate, b.SupplierInvoiceNumber,
                b.PurchaseOrder != null ? b.PurchaseOrder.Number : null, b.Total, b.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<PurchaseBillSummaryDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<PurchaseBillDto> GetAsync(Guid id, CancellationToken ct)
    {
        var b = await db.PurchaseBills.AsNoTracking()
                    .Include(x => x.Supplier).Include(x => x.Warehouse).Include(x => x.PurchaseOrder)
                    .Include(x => x.Lines).ThenInclude(l => l.Product).ThenInclude(p => p.Unit)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Purchase bill not found.");

        var returned = await db.PurchaseReturns.Where(r => r.PurchaseBillId == id).SumAsync(r => (decimal?)r.Total, ct) ?? 0;

        return new PurchaseBillDto(
            b.Id, b.Number, b.Status, b.SupplierId, b.Supplier.Code, b.Supplier.Name,
            b.WarehouseId, b.Warehouse.Name, b.PurchaseOrderId, b.PurchaseOrder?.Number,
            b.BillDate, b.DueDate, b.SupplierInvoiceNumber, b.Notes,
            b.SubTotal, b.DiscountTotal, b.TaxTotal, b.Total, returned,
            b.PostedAt, b.VoidedAt, b.VoidReason,
            await support.UserNameAsync(b.CreatedByUserId, ct), b.CreatedAt,
            b.Lines.OrderBy(l => l.LineNumber).Select(l => new PurchaseBillLineDto(
                l.Id, l.LineNumber, l.ProductId, l.Product.Sku, l.Product.Name, l.Product.Unit.Symbol, l.Product.Type,
                l.PurchaseOrderLineId, l.Quantity, l.ReturnedQuantity, l.UnitCost, l.DiscountPercent, l.TaxPercent,
                l.NetAmount, l.TaxAmount, l.LineTotal)).ToList());
    }

    // ---------- internals ----------

    private async Task PostInTransactionAsync(Guid id, CancellationToken ct)
    {
        var bill = await LockAndLoadAsync(id, ct);
        if (bill.Status != PurchaseBillStatus.Draft)
            throw new BusinessRuleException($"Bill {bill.Number} is already {bill.Status.ToString().ToLower()}.");

        var supplier = await support.ActiveSupplierAsync(bill.SupplierId, ct);
        bill.Number = await numbering.NextAsync(DocumentSeries.PurchaseBill, ct);

        if (bill.PurchaseOrderId is { } orderId)
            await UpdateOrderReceiptsAsync(orderId, bill.Lines, +1, ct);

        var stockLines = await StockLinesAsync(bill.Lines, ct);
        if (stockLines.Count > 0)
        {
            await UpdateAverageCostsAsync(stockLines, ct);
            await stock.ApplyAsync(
                stockLines.Select(l => new StockChange(l.ProductId, bill.WarehouseId, l.Quantity, StockMovementType.PurchaseReceipt, UnitCostOf(l))).ToList(),
                BillReference, bill.Id, $"{bill.Number} from {supplier.Name}", ct);
        }

        if (bill.Total > 0)
            ledger.Post(supplier, LedgerEntryType.PurchaseBill, bill.Total, bill.BillDate, BillReference, bill.Id, bill.Number,
                bill.SupplierInvoiceNumber is null ? $"Purchase bill {bill.Number}" : $"Purchase bill {bill.Number}, supplier invoice {bill.SupplierInvoiceNumber}");

        bill.Status = PurchaseBillStatus.Posted;
        bill.PostedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// New cost = (stock on hand × current cost + value received) ÷ (on hand + received), across all warehouses.
    /// The products are locked first, so two bills for the same product can't both read the old cost.
    /// </summary>
    private async Task UpdateAverageCostsAsync(List<PurchaseBillLine> stockLines, CancellationToken ct)
    {
        var tenantId = currentUser.TenantId!.Value;
        var received = stockLines.GroupBy(l => l.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(l => l.Quantity), Value = g.Sum(l => l.NetAmount) })
            .ToList();
        var ids = received.Select(r => r.ProductId).ToList();

        await db.LockRowsAsync("products", ids, tenantId, ct);
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var onHand = await db.StockLevels.Where(s => ids.Contains(s.ProductId))
            .GroupBy(s => s.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(s => s.Quantity) })
            .ToDictionaryAsync(x => x.ProductId, x => x.Quantity, ct);

        foreach (var r in received)
        {
            var product = products[r.ProductId];
            var existing = Math.Max(0, onHand.GetValueOrDefault(r.ProductId));
            var cost = (existing * product.CostPrice + r.Value) / (existing + r.Quantity);
            product.CostPrice = LineAmounts.Round(cost);
        }
    }

    /// <summary>Adds (+1) or removes (-1) this bill's quantities from the purchase order's received quantities.</summary>
    private async Task UpdateOrderReceiptsAsync(Guid orderId, IEnumerable<PurchaseBillLine> lines, int sign, CancellationToken ct)
    {
        await db.LockRowAsync("purchase_orders", orderId, currentUser.TenantId!.Value, ct);
        var order = await db.PurchaseOrders.Include(o => o.Lines).FirstAsync(o => o.Id == orderId, ct);

        if (sign > 0 && order.Status is not (PurchaseOrderStatus.Open or PurchaseOrderStatus.PartiallyReceived))
            throw new BusinessRuleException($"Purchase order {order.Number} is {order.Status}, so goods can't be received against it.");

        foreach (var line in lines.Where(l => l.PurchaseOrderLineId is not null))
        {
            var orderLine = order.Lines.First(ol => ol.Id == line.PurchaseOrderLineId);
            orderLine.ReceivedQuantity = Math.Max(0, orderLine.ReceivedQuantity + sign * line.Quantity);
        }
        PurchaseOrderService.RefreshStatus(order);
    }

    private async Task<List<PurchaseBillLine>> StockLinesAsync(IEnumerable<PurchaseBillLine> lines, CancellationToken ct)
    {
        var list = lines.ToList();
        var ids = list.Select(l => l.ProductId).Distinct().ToList();
        var stockIds = await db.Products.Where(p => ids.Contains(p.Id) && p.Type == ProductType.Stock).Select(p => p.Id).ToListAsync(ct);
        return list.Where(l => stockIds.Contains(l.ProductId)).ToList();
    }

    /// <summary>Cost of one unit as it goes into stock: after discount, before tax.</summary>
    private static decimal UnitCostOf(PurchaseBillLine line) => Math.Round(line.NetAmount / line.Quantity, 4, MidpointRounding.AwayFromZero);

    private async Task ApplyAsync(PurchaseBill bill, SavePurchaseBillRequest request, CancellationToken ct)
    {
        var supplier = await support.ActiveSupplierAsync(request.SupplierId, ct);
        await support.ActiveWarehouseAsync(request.WarehouseId, ct);
        await support.ValidProductsAsync(request.Lines, ct);

        if (request.PurchaseOrderId is { } orderId)
        {
            var order = await db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == orderId, ct)
                        ?? throw new BusinessRuleException("Purchase order not found.");
            if (order.SupplierId != supplier.Id)
                throw new BusinessRuleException($"Purchase order {order.Number} is for a different supplier.");
            if (order.Status is not (PurchaseOrderStatus.Open or PurchaseOrderStatus.PartiallyReceived))
                throw new BusinessRuleException($"Purchase order {order.Number} is {order.Status}, so goods can't be received against it.");

            foreach (var line in request.Lines.Where(l => l.PurchaseOrderLineId is not null))
            {
                var orderLine = order.Lines.FirstOrDefault(ol => ol.Id == line.PurchaseOrderLineId)
                                ?? throw new BusinessRuleException($"Line {line.PurchaseOrderLineId} is not on purchase order {order.Number}.");
                if (orderLine.ProductId != line.ProductId)
                    throw new BusinessRuleException("A bill line must be for the same product as the order line it receives.");
            }
        }
        else if (request.Lines.Any(l => l.PurchaseOrderLineId is not null))
        {
            throw new BusinessRuleException("purchaseOrderLineId needs purchaseOrderId on the bill.");
        }

        bill.SupplierId = supplier.Id;
        bill.WarehouseId = request.WarehouseId;
        bill.PurchaseOrderId = request.PurchaseOrderId;
        bill.BillDate = request.BillDate ?? PartyLedgerService.Today;
        bill.DueDate = request.DueDate ?? bill.BillDate.AddDays(supplier.PaymentTermsDays);
        if (bill.DueDate < bill.BillDate)
            throw new BusinessRuleException("Due date can't be before the bill date.");
        bill.SupplierInvoiceNumber = PurchaseSupport.Clean(request.SupplierInvoiceNumber);
        bill.Notes = PurchaseSupport.Clean(request.Notes);

        var number = 1;
        foreach (var l in request.Lines)
        {
            var amounts = LineAmounts.Of(l.Quantity, l.UnitCost, l.DiscountPercent, l.TaxPercent);
            bill.Lines.Add(new PurchaseBillLine
            {
                LineNumber = number++,
                ProductId = l.ProductId,
                PurchaseOrderLineId = l.PurchaseOrderLineId,
                Quantity = l.Quantity,
                UnitCost = l.UnitCost,
                DiscountPercent = l.DiscountPercent,
                TaxPercent = l.TaxPercent,
                NetAmount = amounts.Net,
                TaxAmount = amounts.Tax,
                LineTotal = amounts.Total,
            });
        }

        var all = request.Lines.Select(l => LineAmounts.Of(l.Quantity, l.UnitCost, l.DiscountPercent, l.TaxPercent)).ToList();
        bill.SubTotal = all.Sum(a => a.Gross);
        bill.DiscountTotal = all.Sum(a => a.Discount);
        bill.TaxTotal = all.Sum(a => a.Tax);
        bill.Total = all.Sum(a => a.Total);
    }

    private async Task<PurchaseBill> LockAndLoadAsync(Guid id, CancellationToken ct)
    {
        await db.LockRowAsync(BillsTable, id, currentUser.TenantId ?? throw new UnauthorizedException("Not signed in."), ct);
        return await db.PurchaseBills.Include(b => b.Lines).FirstOrDefaultAsync(b => b.Id == id, ct)
               ?? throw new NotFoundException("Purchase bill not found.");
    }

    private static void EnsureDraft(PurchaseBill bill, string action)
    {
        if (bill.Status != PurchaseBillStatus.Draft)
            throw new BusinessRuleException($"Bill {bill.Number} is {bill.Status.ToString().ToLower()} and can't be {action}. Void it instead.");
    }
}

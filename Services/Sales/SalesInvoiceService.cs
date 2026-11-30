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
/// Sales invoices. A draft changes nothing. Posting, in one transaction:
/// 1. gives it the next INV- number,
/// 2. lines billing a challan: marks the challan line as invoiced (the stock already left);
///    other stock lines: takes the goods out of the invoice's warehouse,
/// 3. records each line's unit cost, for cost of goods sold,
/// 4. updates delivered / invoiced quantities on the linked sales order,
/// 5. checks the customer's credit limit,
/// 6. adds the total to what the customer owes, and takes off the withholding tax they deduct at source.
/// Voiding reverses 2, 4 and 6 (not allowed once goods were returned against it).
/// </summary>
public sealed class SalesInvoiceService(
    AppDbContext db,
    SalesSupport support,
    DeliveryChallanService challans,
    StockService stock,
    PartyLedgerService ledger,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    public const string InvoiceReference = "SalesInvoice";
    private const string InvoicesTable = "sales_invoices";

    public async Task<SalesInvoiceDto> CreateAsync(SaveSalesInvoiceRequest request, CancellationToken ct)
    {
        var id = await db.InTransactionAsync(async () =>
        {
            var invoice = new SalesInvoice { CreatedByUserId = currentUser.UserId };
            await ApplyAsync(invoice, request, ct);
            db.SalesInvoices.Add(invoice);
            await db.SaveChangesAsync(ct);

            if (request.Post) await PostInTransactionAsync(invoice.Id, ct);
            return invoice.Id;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Drafts only. Replaces the header and all lines.</summary>
    public async Task<SalesInvoiceDto> UpdateAsync(Guid id, SaveSalesInvoiceRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var invoice = await LockAndLoadAsync(id, ct);
            EnsureDraft(invoice, "edited");

            db.SalesInvoiceLines.RemoveRange(invoice.Lines);
            invoice.Lines = [];
            await ApplyAsync(invoice, request, ct);
            db.SalesInvoiceLines.AddRange(invoice.Lines);
            await db.SaveChangesAsync(ct);

            if (request.Post) await PostInTransactionAsync(invoice.Id, ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Draft invoice for everything on a posted challan not yet invoiced, with the order's tax and retention terms.</summary>
    public async Task<SalesInvoiceDto> CreateFromChallanAsync(Guid challanId, CancellationToken ct)
    {
        var lines = await challans.UninvoicedLinesAsync(challanId, ct);
        var challan = await db.DeliveryChallans.AsNoTracking().Include(c => c.SalesOrder).FirstAsync(c => c.Id == challanId, ct);
        var order = challan.SalesOrder;

        return await CreateAsync(new SaveSalesInvoiceRequest(
            challan.CustomerId, challan.WarehouseId, challan.SalesOrderId, null, null,
            order?.CustomerReference, null, lines,
            order?.WithholdingTaxPercent ?? 0, order?.RetentionPercent ?? 0), ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var invoice = await LockAndLoadAsync(id, ct);
            EnsureDraft(invoice, "deleted");
            db.SalesInvoices.Remove(invoice);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
    }

    public async Task<SalesInvoiceDto> PostAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () => { await PostInTransactionAsync(id, ct); return true; }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<SalesInvoiceDto> VoidAsync(Guid id, VoidSalesDocumentRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var invoice = await LockAndLoadAsync(id, ct);
            if (invoice.Status != SalesDocumentStatus.Posted)
                throw new BusinessRuleException(invoice.Status == SalesDocumentStatus.Voided
                    ? $"Invoice {invoice.Number} is already void."
                    : "Only posted invoices can be voided. Delete the draft instead.");
            if (await db.SalesReturns.AnyAsync(r => r.SalesInvoiceId == id, ct))
                throw new BusinessRuleException($"Invoice {invoice.Number} has returns against it, so it can't be voided.");

            var customer = await db.Parties.FirstAsync(p => p.Id == invoice.CustomerId, ct);
            var reason = request.Reason.Trim();
            var note = $"Void {invoice.Number}: {reason}";

            await ApplyToChallansAsync(invoice, -1, ct);

            if (invoice.SalesOrderId is { } orderId)
                await support.ApplyToOrderAsync(orderId, OrderChanges(invoice, -1), ct);

            var direct = await DirectStockLinesAsync(invoice, ct);
            if (direct.Count > 0)
                await stock.ApplyAsync(
                    direct.Select(l => new StockChange(l.ProductId, invoice.WarehouseId, l.Quantity, StockMovementType.SaleVoid, l.UnitCost)).ToList(),
                    InvoiceReference, invoice.Id, note, ct);

            var today = PartyLedgerService.Today;
            if (invoice.Total > 0)
                ledger.Post(customer, LedgerEntryType.SalesInvoiceVoid, -invoice.Total, today, InvoiceReference, invoice.Id, invoice.Number, note);
            if (invoice.WithholdingTaxAmount > 0)
                ledger.Post(customer, LedgerEntryType.WithholdingTaxVoid, invoice.WithholdingTaxAmount, today, InvoiceReference, invoice.Id, invoice.Number,
                    $"Void {invoice.Number}: withholding tax reversed");

            invoice.Status = SalesDocumentStatus.Voided;
            invoice.VoidedAt = DateTime.UtcNow;
            invoice.VoidReason = reason;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    public async Task<PagedResult<SalesInvoiceSummaryDto>> ListAsync(SalesInvoiceQuery query, CancellationToken ct)
    {
        var invoices = db.SalesInvoices.AsNoTracking();
        if (query.Status is { } status) invoices = invoices.Where(i => i.Status == status);
        if (query.CustomerId is { } customerId) invoices = invoices.Where(i => i.CustomerId == customerId);
        if (query.SalesOrderId is { } orderId) invoices = invoices.Where(i => i.SalesOrderId == orderId);
        if (query.From is { } from) invoices = invoices.Where(i => i.InvoiceDate >= from);
        if (query.To is { } to) invoices = invoices.Where(i => i.InvoiceDate <= to);
        if (Search.Pattern(query.Search) is { } pattern)
            invoices = invoices.Where(i =>
                EF.Functions.ILike(i.Number!, pattern, Search.Escape) ||
                EF.Functions.ILike(i.CustomerReference!, pattern, Search.Escape) ||
                EF.Functions.ILike(i.Customer.Name, pattern, Search.Escape));

        var total = await invoices.CountAsync(ct);
        var items = await invoices
            .OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.CreatedAt)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(i => new SalesInvoiceSummaryDto(
                i.Id, i.Number, i.Status, i.CustomerId, i.Customer.Code, i.Customer.Name, i.Warehouse.Name,
                i.SalesOrder != null ? i.SalesOrder.Number : null, i.InvoiceDate, i.DueDate, i.CustomerReference,
                i.Total, i.WithholdingTaxAmount, i.RetentionAmount, i.Total - i.WithholdingTaxAmount - i.RetentionAmount,
                i.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<SalesInvoiceSummaryDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<SalesInvoiceDto> GetAsync(Guid id, CancellationToken ct)
    {
        var i = await db.SalesInvoices.AsNoTracking()
                    .Include(x => x.Customer).Include(x => x.Warehouse).Include(x => x.SalesOrder)
                    .Include(x => x.Lines).ThenInclude(l => l.Product).ThenInclude(p => p.Unit)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Sales invoice not found.");

        var challanLineIds = i.Lines.Where(l => l.DeliveryChallanLineId != null).Select(l => l.DeliveryChallanLineId!.Value).ToList();
        var challanNumbers = challanLineIds.Count == 0
            ? new Dictionary<Guid, string?>()
            : await db.DeliveryChallanLines.AsNoTracking()
                .Where(l => challanLineIds.Contains(l.Id))
                .Join(db.DeliveryChallans, l => l.DeliveryChallanId, c => c.Id, (l, c) => new { l.Id, c.Number })
                .ToDictionaryAsync(x => x.Id, x => x.Number, ct);

        var returns = await db.SalesReturns.AsNoTracking().Where(r => r.SalesInvoiceId == id)
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Sum(r => r.Total), Wht = g.Sum(r => r.WithholdingTaxAmount), Retention = g.Sum(r => r.RetentionAmount) })
            .FirstOrDefaultAsync(ct);

        var beforeTax = i.SubTotal - i.DiscountTotal;
        return new SalesInvoiceDto(
            i.Id, i.Number, i.Status, i.CustomerId, i.Customer.Code, i.Customer.Name, i.Customer.TaxNumber,
            i.WarehouseId, i.Warehouse.Name, i.SalesOrderId, i.SalesOrder?.Number,
            i.InvoiceDate, i.DueDate, i.CustomerReference, i.Notes,
            i.SubTotal, i.DiscountTotal, i.TaxTotal, i.Total,
            i.WithholdingTaxPercent, i.WithholdingTaxAmount,
            i.RetentionPercent, i.RetentionAmount, i.RetentionDueDate,
            i.Total - i.WithholdingTaxAmount - i.RetentionAmount, i.CostTotal, beforeTax - i.CostTotal,
            returns?.Total ?? 0, returns?.Wht ?? 0, returns?.Retention ?? 0,
            i.PostedAt, i.VoidedAt, i.VoidReason,
            await support.UserNameAsync(i.CreatedByUserId, ct), i.CreatedAt,
            i.Lines.OrderBy(l => l.LineNumber).Select(l => new SalesInvoiceLineDto(
                l.Id, l.LineNumber, l.ProductId, l.Product.Sku, l.Product.Name, l.Product.Unit.Symbol, l.Product.Type,
                l.SalesOrderLineId, l.DeliveryChallanLineId,
                l.DeliveryChallanLineId is { } cl ? challanNumbers.GetValueOrDefault(cl) : null,
                l.Quantity, l.ReturnedQuantity, l.UnitPrice, l.DiscountPercent, l.TaxPercent,
                l.NetAmount, l.TaxAmount, l.LineTotal, l.UnitCost)).ToList());
    }

    // ---------- internals ----------

    private async Task PostInTransactionAsync(Guid id, CancellationToken ct)
    {
        var invoice = await LockAndLoadAsync(id, ct);
        if (invoice.Status != SalesDocumentStatus.Draft)
            throw new BusinessRuleException($"Invoice {invoice.Number} is already {invoice.Status.ToString().ToLower()}.");

        var customer = await support.ActiveCustomerAsync(invoice.CustomerId, ct);
        await support.CheckCreditLimitAsync(customer, invoice.Total - invoice.WithholdingTaxAmount, ct);
        invoice.Number = await numbering.NextAsync(DocumentSeries.SalesInvoice, ct);

        // Challan lines: cost comes from the challan, stock already left.
        await ApplyToChallansAsync(invoice, +1, ct);

        if (invoice.SalesOrderId is { } orderId)
            await support.ApplyToOrderAsync(orderId, OrderChanges(invoice, +1), ct);

        // Other stock lines leave now at today's average cost.
        var direct = await DirectStockLinesAsync(invoice, ct);
        if (direct.Count > 0)
        {
            var ids = direct.Select(l => l.ProductId).Distinct().ToList();
            var costs = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.CostPrice, ct);
            foreach (var line in direct) line.UnitCost = costs[line.ProductId];

            await stock.ApplyAsync(
                direct.Select(l => new StockChange(l.ProductId, invoice.WarehouseId, -l.Quantity, StockMovementType.Sale, l.UnitCost)).ToList(),
                InvoiceReference, invoice.Id, $"{invoice.Number} to {customer.Name}", ct);
        }

        invoice.CostTotal = invoice.Lines.Sum(l => SalesSupport.CostOf(l.Quantity, l.UnitCost));

        if (invoice.Total > 0)
            ledger.Post(customer, LedgerEntryType.SalesInvoice, invoice.Total, invoice.InvoiceDate, InvoiceReference, invoice.Id, invoice.Number,
                invoice.CustomerReference is null ? $"Invoice {invoice.Number}" : $"Invoice {invoice.Number}, ref {invoice.CustomerReference}");
        if (invoice.WithholdingTaxAmount > 0)
            ledger.Post(customer, LedgerEntryType.WithholdingTax, -invoice.WithholdingTaxAmount, invoice.InvoiceDate, InvoiceReference, invoice.Id, invoice.Number,
                $"Income tax withheld at source ({invoice.WithholdingTaxPercent:0.##}%) on {invoice.Number}");

        invoice.Status = SalesDocumentStatus.Posted;
        invoice.PostedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Adds (+1) or removes (-1) this invoice's quantities on the challan lines it bills.
    /// On posting it also copies each challan line's unit cost onto the invoice line.
    /// </summary>
    private async Task ApplyToChallansAsync(SalesInvoice invoice, int sign, CancellationToken ct)
    {
        var billed = invoice.Lines.Where(l => l.DeliveryChallanLineId is not null).ToList();
        if (billed.Count == 0) return;

        var lineIds = billed.Select(l => l.DeliveryChallanLineId!.Value).Distinct().ToList();
        var challanIds = await db.DeliveryChallanLines.Where(l => lineIds.Contains(l.Id)).Select(l => l.DeliveryChallanId).Distinct().ToListAsync(ct);
        // Locking the challans stops two invoices billing the same pieces at once.
        await db.LockRowsAsync(DeliveryChallanService.ChallansTable, challanIds, currentUser.TenantId!.Value, ct);

        var challans = await db.DeliveryChallans.Include(c => c.Lines).ThenInclude(l => l.Product).ThenInclude(p => p.Unit)
            .Where(c => challanIds.Contains(c.Id)).ToListAsync(ct);
        var challanLines = challans.SelectMany(c => c.Lines.Select(l => (Challan: c, Line: l))).ToDictionary(x => x.Line.Id);

        foreach (var group in billed.GroupBy(l => l.DeliveryChallanLineId!.Value))
        {
            var (challan, line) = challanLines[group.Key];
            var quantity = group.Sum(l => l.Quantity);

            if (sign > 0)
            {
                if (challan.Status != SalesDocumentStatus.Posted)
                    throw new BusinessRuleException($"Challan {challan.Number ?? "(draft)"} is {challan.Status.ToString().ToLower()}; only posted challans can be invoiced.");
                var remaining = line.Quantity - line.InvoicedQuantity;
                if (quantity > remaining)
                    throw new BusinessRuleException(
                        $"Only {remaining:0.###} {line.Product.Unit.Symbol} of '{line.Product.Name}' on challan {challan.Number} is left to invoice.");
                foreach (var invoiceLine in group) invoiceLine.UnitCost = line.UnitCost;
            }

            line.InvoicedQuantity = Math.Max(0, line.InvoicedQuantity + sign * quantity);
        }
    }

    /// <summary>Order lines billed by this invoice. Lines that don't bill a challan also deliver.</summary>
    private static List<OrderLineChange> OrderChanges(SalesInvoice invoice, int sign) =>
        invoice.Lines.Where(l => l.SalesOrderLineId is not null)
            .Select(l => new OrderLineChange(
                l.SalesOrderLineId!.Value,
                l.DeliveryChallanLineId is null ? sign * l.Quantity : 0,
                sign * l.Quantity))
            .ToList();

    /// <summary>Stock-product lines that don't bill a challan: these move stock when the invoice is posted or voided.</summary>
    private async Task<List<SalesInvoiceLine>> DirectStockLinesAsync(SalesInvoice invoice, CancellationToken ct)
    {
        var direct = invoice.Lines.Where(l => l.DeliveryChallanLineId is null).ToList();
        var ids = direct.Select(l => l.ProductId).Distinct().ToList();
        var stockIds = await db.Products.Where(p => ids.Contains(p.Id) && p.Type == ProductType.Stock).Select(p => p.Id).ToListAsync(ct);
        return direct.Where(l => stockIds.Contains(l.ProductId)).ToList();
    }

    private async Task ApplyAsync(SalesInvoice invoice, SaveSalesInvoiceRequest request, CancellationToken ct)
    {
        var customer = await support.ActiveCustomerAsync(request.CustomerId, ct);
        await support.ActiveWarehouseAsync(request.WarehouseId, ct);
        await support.ValidProductsAsync(request.Lines.Select(l => (l.ProductId, l.Quantity)), ct);

        // Challan lines being billed.
        var challanLineIds = request.Lines.Where(l => l.DeliveryChallanLineId is not null).Select(l => l.DeliveryChallanLineId!.Value).Distinct().ToList();
        var challans = challanLineIds.Count == 0 ? [] : await db.DeliveryChallans.AsNoTracking().Include(c => c.Lines)
            .Where(c => c.Lines.Any(l => challanLineIds.Contains(l.Id))).ToListAsync(ct);
        var challanLines = challans.SelectMany(c => c.Lines.Select(l => (Challan: c, Line: l))).ToDictionary(x => x.Line.Id);

        foreach (var id in challanLineIds)
        {
            if (!challanLines.TryGetValue(id, out var x))
                throw new BusinessRuleException($"Challan line {id} not found.");
            if (x.Challan.CustomerId != customer.Id)
                throw new BusinessRuleException($"Challan {x.Challan.Number} is for a different customer.");
            if (x.Challan.Status != SalesDocumentStatus.Posted)
                throw new BusinessRuleException($"Challan {x.Challan.Number ?? "(draft)"} isn't posted, so it can't be invoiced.");
        }
        foreach (var l in request.Lines.Where(l => l.DeliveryChallanLineId is not null))
        {
            var x = challanLines[l.DeliveryChallanLineId!.Value];
            if (x.Line.ProductId != l.ProductId)
                throw new BusinessRuleException($"A line billing challan {x.Challan.Number} must be for the same product as the challan line.");
        }

        // The order this invoice bills: the one given, or the one its challans were delivered against.
        var challanOrders = challans.Where(c => c.SalesOrderId != null).Select(c => c.SalesOrderId!.Value).Distinct().ToList();
        var orderId = request.SalesOrderId;
        if (orderId is null && challanOrders.Count > 1)
            throw new BusinessRuleException("These challans belong to different sales orders. Invoice one order at a time.");
        if (orderId is null && challanOrders.Count == 1) orderId = challanOrders[0];
        if (orderId is { } oid && challanOrders.Any(o => o != oid))
            throw new BusinessRuleException("Some challans belong to a different sales order than this invoice.");

        if (orderId is { } orderGuid)
        {
            var order = await db.SalesOrders.AsNoTracking().Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == orderGuid, ct)
                        ?? throw new BusinessRuleException("Sales order not found.");
            if (order.CustomerId != customer.Id)
                throw new BusinessRuleException($"Sales order {order.Number} is for a different customer.");
            if (order.Status is SalesOrderStatus.Draft or SalesOrderStatus.Cancelled)
                throw new BusinessRuleException($"Sales order {order.Number} is {order.Status}, so nothing can be invoiced against it.");

            foreach (var line in request.Lines.Where(l => l.SalesOrderLineId is not null))
            {
                var orderLine = order.Lines.FirstOrDefault(ol => ol.Id == line.SalesOrderLineId)
                                ?? throw new BusinessRuleException($"Line {line.SalesOrderLineId} is not on sales order {order.Number}.");
                if (orderLine.ProductId != line.ProductId)
                    throw new BusinessRuleException("An invoice line must be for the same product as the order line it bills.");
            }
        }
        else if (request.Lines.Any(l => l.SalesOrderLineId is not null))
        {
            throw new BusinessRuleException("salesOrderLineId needs salesOrderId on the invoice.");
        }

        invoice.CustomerId = customer.Id;
        invoice.WarehouseId = request.WarehouseId;
        invoice.SalesOrderId = orderId;
        invoice.InvoiceDate = request.InvoiceDate ?? PartyLedgerService.Today;
        invoice.DueDate = request.DueDate ?? invoice.InvoiceDate.AddDays(customer.PaymentTermsDays);
        if (invoice.DueDate < invoice.InvoiceDate)
            throw new BusinessRuleException("Due date can't be before the invoice date.");
        invoice.CustomerReference = SalesSupport.Clean(request.CustomerReference);
        invoice.Notes = SalesSupport.Clean(request.Notes);

        var number = 1;
        var all = new List<LineAmounts>();
        foreach (var l in request.Lines)
        {
            var amounts = LineAmounts.Of(l.Quantity, l.UnitPrice, l.DiscountPercent, l.TaxPercent);
            all.Add(amounts);
            invoice.Lines.Add(new SalesInvoiceLine
            {
                LineNumber = number++,
                ProductId = l.ProductId,
                DeliveryChallanLineId = l.DeliveryChallanLineId,
                SalesOrderLineId = l.SalesOrderLineId
                                   ?? (l.DeliveryChallanLineId is { } cl ? challanLines[cl].Line.SalesOrderLineId : null),
                Quantity = l.Quantity,
                UnitPrice = l.UnitPrice,
                DiscountPercent = l.DiscountPercent,
                TaxPercent = l.TaxPercent,
                NetAmount = amounts.Net,
                TaxAmount = amounts.Tax,
                LineTotal = amounts.Total,
            });
        }

        invoice.SubTotal = all.Sum(a => a.Gross);
        invoice.DiscountTotal = all.Sum(a => a.Discount);
        invoice.TaxTotal = all.Sum(a => a.Tax);
        invoice.Total = all.Sum(a => a.Total);

        invoice.WithholdingTaxPercent = request.WithholdingTaxPercent;
        invoice.WithholdingTaxAmount = LineAmounts.Round((invoice.SubTotal - invoice.DiscountTotal) * request.WithholdingTaxPercent / 100);
        invoice.RetentionPercent = request.RetentionPercent;
        invoice.RetentionAmount = LineAmounts.Round(invoice.Total * request.RetentionPercent / 100);
        invoice.RetentionDueDate = request.RetentionPercent > 0 ? request.RetentionDueDate : null;
    }

    private async Task<SalesInvoice> LockAndLoadAsync(Guid id, CancellationToken ct)
    {
        await db.LockRowAsync(InvoicesTable, id, currentUser.TenantId ?? throw new UnauthorizedException("Not signed in."), ct);
        return await db.SalesInvoices.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id, ct)
               ?? throw new NotFoundException("Sales invoice not found.");
    }

    private static void EnsureDraft(SalesInvoice invoice, string action)
    {
        if (invoice.Status != SalesDocumentStatus.Draft)
            throw new BusinessRuleException($"Invoice {invoice.Number} is {invoice.Status.ToString().ToLower()} and can't be {action}. Void it instead.");
    }
}

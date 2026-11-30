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
/// Goods a customer sends back against a posted invoice. In one transaction: brings the stock back in
/// at the cost it left at, reduces what the customer owes, and records the returned quantity on the
/// invoice so the same goods can't be returned twice. Amounts are the invoice's own prices, pro rata.
///
/// The invoice's withholding tax and retention shrink pro rata too. The withholding share was already
/// taken off the customer's balance when the invoice was posted, so the balance goes down by
/// (return total − withholding share). Sales order quantities are left as they are.
/// </summary>
public sealed class SalesReturnService(
    AppDbContext db,
    SalesSupport support,
    StockService stock,
    PartyLedgerService ledger,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    public const string ReturnReference = "SalesReturn";

    public async Task<SalesReturnDto> CreateAsync(CreateSalesReturnRequest request, CancellationToken ct)
    {
        var returnId = await db.InTransactionAsync(async () =>
        {
            var tenantId = currentUser.TenantId ?? throw new UnauthorizedException("Not signed in.");
            // Locking the invoice stops two returns at once from both passing the "not returned yet" check.
            await db.LockRowAsync("sales_invoices", request.SalesInvoiceId, tenantId, ct);
            var invoice = await db.SalesInvoices
                              .Include(i => i.Lines).ThenInclude(l => l.Product).ThenInclude(p => p.Unit)
                              .FirstOrDefaultAsync(i => i.Id == request.SalesInvoiceId, ct)
                          ?? throw new BusinessRuleException("Sales invoice not found.");
            if (invoice.Status != SalesDocumentStatus.Posted)
                throw new BusinessRuleException("Goods can only be returned against a posted invoice.");

            var returnDate = request.ReturnDate ?? PartyLedgerService.Today;
            if (returnDate < invoice.InvoiceDate)
                throw new BusinessRuleException("The return date can't be before the invoice date.");

            var warehouseId = request.WarehouseId ?? invoice.WarehouseId;
            await support.ActiveWarehouseAsync(warehouseId, ct);

            var ret = new SalesReturn
            {
                Number = await numbering.NextAsync(DocumentSeries.SalesReturn, ct),
                SalesInvoiceId = invoice.Id,
                CustomerId = invoice.CustomerId,
                WarehouseId = warehouseId,
                ReturnDate = returnDate,
                Reason = request.Reason.Trim(),
                CreatedByUserId = currentUser.UserId,
            };

            var changes = new List<StockChange>();
            foreach (var group in request.Lines.GroupBy(l => l.SalesInvoiceLineId))
            {
                var line = invoice.Lines.FirstOrDefault(l => l.Id == group.Key)
                           ?? throw new BusinessRuleException($"Line {group.Key} is not on invoice {invoice.Number}.");
                var quantity = group.Sum(l => l.Quantity);
                var remaining = line.Quantity - line.ReturnedQuantity;
                if (quantity > remaining)
                    throw new BusinessRuleException(
                        $"Only {remaining:0.###} {line.Product.Unit.Symbol} of '{line.Product.Name}' can still be returned on {invoice.Number}.");
                PurchaseSupport.CheckWholeNumber(line.Product, quantity);

                var net = LineAmounts.Round(line.NetAmount * quantity / line.Quantity);
                var tax = LineAmounts.Round(line.TaxAmount * quantity / line.Quantity);
                ret.Lines.Add(new SalesReturnLine
                {
                    SalesInvoiceLineId = line.Id,
                    ProductId = line.ProductId,
                    Quantity = quantity,
                    NetAmount = net,
                    TaxAmount = tax,
                    LineTotal = net + tax,
                    UnitCost = line.UnitCost,
                });
                line.ReturnedQuantity += quantity;

                if (line.Product.Type == ProductType.Stock)
                    changes.Add(new StockChange(line.ProductId, warehouseId, quantity, StockMovementType.SalesReturn, line.UnitCost));
            }

            ret.SubTotal = ret.Lines.Sum(l => l.NetAmount);
            ret.TaxTotal = ret.Lines.Sum(l => l.TaxAmount);
            ret.Total = ret.Lines.Sum(l => l.LineTotal);
            ret.CostTotal = ret.Lines.Sum(l => SalesSupport.CostOf(l.Quantity, l.UnitCost));

            var invoiceBeforeTax = invoice.SubTotal - invoice.DiscountTotal;
            ret.WithholdingTaxAmount = invoiceBeforeTax == 0 ? 0
                : LineAmounts.Round(invoice.WithholdingTaxAmount * ret.SubTotal / invoiceBeforeTax);
            ret.RetentionAmount = invoice.Total == 0 ? 0
                : LineAmounts.Round(invoice.RetentionAmount * ret.Total / invoice.Total);
            db.SalesReturns.Add(ret);

            if (changes.Count > 0)
                await stock.ApplyAsync(changes, ReturnReference, ret.Id, $"{ret.Number} against {invoice.Number}: {ret.Reason}", ct);

            var credited = ret.Total - ret.WithholdingTaxAmount;
            if (credited > 0)
            {
                var customer = await db.Parties.FirstAsync(p => p.Id == invoice.CustomerId, ct);
                ledger.Post(customer, LedgerEntryType.SalesReturn, -credited, ret.ReturnDate, ReturnReference, ret.Id, ret.Number,
                    ret.WithholdingTaxAmount > 0
                        ? $"Return {ret.Number} against {invoice.Number} (net of {ret.WithholdingTaxAmount:N2} withholding tax): {ret.Reason}"
                        : $"Return {ret.Number} against {invoice.Number}: {ret.Reason}");
            }

            await db.SaveChangesAsync(ct);
            return ret.Id;
        }, ct);

        return await GetAsync(returnId, ct);
    }

    public async Task<PagedResult<SalesReturnDto>> ListAsync(SalesReturnQuery query, CancellationToken ct)
    {
        var returns = db.SalesReturns.AsNoTracking();
        if (query.CustomerId is { } customerId) returns = returns.Where(r => r.CustomerId == customerId);
        if (query.SalesInvoiceId is { } invoiceId) returns = returns.Where(r => r.SalesInvoiceId == invoiceId);
        if (query.From is { } from) returns = returns.Where(r => r.ReturnDate >= from);
        if (query.To is { } to) returns = returns.Where(r => r.ReturnDate <= to);

        var total = await returns.CountAsync(ct);
        var ids = await returns
            .OrderByDescending(r => r.ReturnDate).ThenByDescending(r => r.Number)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(r => r.Id)
            .ToListAsync(ct);

        var items = new List<SalesReturnDto>(ids.Count);
        foreach (var id in ids) items.Add(await GetAsync(id, ct));
        return new PagedResult<SalesReturnDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<SalesReturnDto> GetAsync(Guid id, CancellationToken ct)
    {
        var r = await db.SalesReturns.AsNoTracking()
                    .Include(x => x.Customer).Include(x => x.SalesInvoice).Include(x => x.Warehouse)
                    .Include(x => x.Lines).ThenInclude(l => l.Product)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Sales return not found.");

        return new SalesReturnDto(
            r.Id, r.Number, r.SalesInvoiceId, r.SalesInvoice.Number,
            r.CustomerId, r.Customer.Code, r.Customer.Name, r.WarehouseId, r.Warehouse.Name,
            r.ReturnDate, r.Reason, r.SubTotal, r.TaxTotal, r.Total,
            r.WithholdingTaxAmount, r.RetentionAmount, r.Total - r.WithholdingTaxAmount,
            await support.UserNameAsync(r.CreatedByUserId, ct), r.CreatedAt,
            r.Lines.Select(l => new SalesReturnLineDto(
                l.Id, l.SalesInvoiceLineId, l.ProductId, l.Product.Sku, l.Product.Name,
                l.Quantity, l.NetAmount, l.TaxAmount, l.LineTotal)).ToList());
    }
}

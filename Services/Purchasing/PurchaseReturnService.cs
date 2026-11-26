using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Parties;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Purchasing;

/// <summary>
/// Goods sent back to a supplier against a posted bill. In one transaction: takes the stock out of
/// the bill's warehouse, reduces what we owe the supplier, and records the returned quantity on
/// the bill so the same goods can't be returned twice. Amounts are the bill's own prices, pro rata.
/// </summary>
public sealed class PurchaseReturnService(
    AppDbContext db,
    PurchaseSupport support,
    StockService stock,
    PartyLedgerService ledger,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    public const string ReturnReference = "PurchaseReturn";

    public async Task<PurchaseReturnDto> CreateAsync(CreatePurchaseReturnRequest request, CancellationToken ct)
    {
        var returnId = await db.InTransactionAsync(async () =>
        {
            var tenantId = currentUser.TenantId ?? throw new UnauthorizedException("Not signed in.");
            // Locking the bill stops two returns at once from both passing the "not returned yet" check.
            await db.LockRowAsync("purchase_bills", request.PurchaseBillId, tenantId, ct);
            var bill = await db.PurchaseBills
                           .Include(b => b.Lines).ThenInclude(l => l.Product).ThenInclude(p => p.Unit)
                           .FirstOrDefaultAsync(b => b.Id == request.PurchaseBillId, ct)
                       ?? throw new BusinessRuleException("Purchase bill not found.");
            if (bill.Status != PurchaseBillStatus.Posted)
                throw new BusinessRuleException("Goods can only be returned against a posted bill.");

            var returnDate = request.ReturnDate ?? PartyLedgerService.Today;
            if (returnDate < bill.BillDate)
                throw new BusinessRuleException("The return date can't be before the bill date.");

            var ret = new PurchaseReturn
            {
                Number = await numbering.NextAsync(DocumentSeries.PurchaseReturn, ct),
                PurchaseBillId = bill.Id,
                SupplierId = bill.SupplierId,
                WarehouseId = bill.WarehouseId,
                ReturnDate = returnDate,
                Reason = request.Reason.Trim(),
                CreatedByUserId = currentUser.UserId,
            };

            var changes = new List<StockChange>();
            foreach (var group in request.Lines.GroupBy(l => l.PurchaseBillLineId))
            {
                var line = bill.Lines.FirstOrDefault(l => l.Id == group.Key)
                           ?? throw new BusinessRuleException($"Line {group.Key} is not on bill {bill.Number}.");
                var quantity = group.Sum(l => l.Quantity);
                var remaining = line.Quantity - line.ReturnedQuantity;
                if (quantity > remaining)
                    throw new BusinessRuleException(
                        $"Only {remaining:0.###} {line.Product.Unit.Symbol} of '{line.Product.Name}' can still be returned on {bill.Number}.");
                PurchaseSupport.CheckWholeNumber(line.Product, quantity);

                var net = LineAmounts.Round(line.NetAmount * quantity / line.Quantity);
                var tax = LineAmounts.Round(line.TaxAmount * quantity / line.Quantity);
                ret.Lines.Add(new PurchaseReturnLine
                {
                    PurchaseBillLineId = line.Id,
                    ProductId = line.ProductId,
                    Quantity = quantity,
                    NetAmount = net,
                    TaxAmount = tax,
                    LineTotal = net + tax,
                });
                line.ReturnedQuantity += quantity;

                if (line.Product.Type == ProductType.Stock)
                    changes.Add(new StockChange(line.ProductId, bill.WarehouseId, -quantity, StockMovementType.PurchaseReturn,
                        Math.Round(net / quantity, 4, MidpointRounding.AwayFromZero)));
            }

            ret.SubTotal = ret.Lines.Sum(l => l.NetAmount);
            ret.TaxTotal = ret.Lines.Sum(l => l.TaxAmount);
            ret.Total = ret.Lines.Sum(l => l.LineTotal);
            db.PurchaseReturns.Add(ret);

            if (changes.Count > 0)
                await stock.ApplyAsync(changes, ReturnReference, ret.Id, $"{ret.Number} against {bill.Number}: {ret.Reason}", ct);

            if (ret.Total > 0)
            {
                var supplier = await db.Parties.FirstAsync(p => p.Id == bill.SupplierId, ct);
                ledger.Post(supplier, LedgerEntryType.PurchaseReturn, -ret.Total, ret.ReturnDate, ReturnReference, ret.Id, ret.Number,
                    $"Return {ret.Number} against {bill.Number}: {ret.Reason}");
            }

            await db.SaveChangesAsync(ct);
            return ret.Id;
        }, ct);

        return await GetAsync(returnId, ct);
    }

    public async Task<PagedResult<PurchaseReturnDto>> ListAsync(PurchaseReturnQuery query, CancellationToken ct)
    {
        var returns = db.PurchaseReturns.AsNoTracking();
        if (query.SupplierId is { } supplierId) returns = returns.Where(r => r.SupplierId == supplierId);
        if (query.PurchaseBillId is { } billId) returns = returns.Where(r => r.PurchaseBillId == billId);
        if (query.From is { } from) returns = returns.Where(r => r.ReturnDate >= from);
        if (query.To is { } to) returns = returns.Where(r => r.ReturnDate <= to);

        var total = await returns.CountAsync(ct);
        var ids = await returns
            .OrderByDescending(r => r.ReturnDate).ThenByDescending(r => r.Number)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(r => r.Id)
            .ToListAsync(ct);

        var items = new List<PurchaseReturnDto>(ids.Count);
        foreach (var id in ids) items.Add(await GetAsync(id, ct));
        return new PagedResult<PurchaseReturnDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<PurchaseReturnDto> GetAsync(Guid id, CancellationToken ct)
    {
        var r = await db.PurchaseReturns.AsNoTracking()
                    .Include(x => x.Supplier).Include(x => x.PurchaseBill)
                    .Include(x => x.Lines).ThenInclude(l => l.Product)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Purchase return not found.");

        return new PurchaseReturnDto(
            r.Id, r.Number, r.PurchaseBillId, r.PurchaseBill.Number,
            r.SupplierId, r.Supplier.Code, r.Supplier.Name, r.WarehouseId,
            r.ReturnDate, r.Reason, r.SubTotal, r.TaxTotal, r.Total,
            await support.UserNameAsync(r.CreatedByUserId, ct), r.CreatedAt,
            r.Lines.Select(l => new PurchaseReturnLineDto(
                l.Id, l.PurchaseBillLineId, l.ProductId, l.Product.Sku, l.Product.Name,
                l.Quantity, l.NetAmount, l.TaxAmount, l.LineTotal)).ToList());
    }
}

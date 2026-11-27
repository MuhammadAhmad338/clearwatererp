using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Parties;
using ClearwaterERP.Api.Services.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Manufacturing;

/// <summary>
/// Production orders: Draft → Released → InProgress → Completed (or Cancelled).
///
/// Issue:    raw material store → WIP, at each component's current average cost.
/// Return:   unused material WIP → raw material store.
/// Output:   finished units into the finished goods warehouse. Each component is used up from WIP at
///           BOM quantity + expected wastage (cumulative, so whole-unit components round correctly over
///           several partial outputs). Finished cost = material used + labour + overhead per unit, and
///           the product's average cost is updated.
/// Complete: whatever is still in WIP for the order is written off as wastage, i.e. lost beyond what
///           the BOM allows. That is the number that exposes theft or careless cutting.
/// </summary>
public sealed class ProductionOrderService(
    AppDbContext db,
    StockService stock,
    AverageCostService averageCost,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    public const string EntryReference = "ProductionEntry";
    private const string OrdersTable = "production_orders";

    // ---------- planning ----------

    public async Task<ProductionOrderDto> CreateAsync(SaveProductionOrderRequest request, CancellationToken ct)
    {
        var id = await db.InTransactionAsync(async () =>
        {
            var order = new ProductionOrder { Number = "", CreatedByUserId = currentUser.UserId };
            await ApplyAsync(order, request, ct);
            order.Number = await numbering.NextAsync(DocumentSeries.ProductionOrder, ct);
            db.ProductionOrders.Add(order);
            await db.SaveChangesAsync(ct);
            return order.Id;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Drafts only. Copies the BOM's lines again, so BOM edits made since are picked up.</summary>
    public async Task<ProductionOrderDto> UpdateAsync(Guid id, SaveProductionOrderRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            if (order.Status != ProductionOrderStatus.Draft)
                throw new BusinessRuleException($"{order.Number} is {order.Status} and can no longer be edited.");

            db.ProductionOrderLines.RemoveRange(order.Lines);
            order.Lines = [];
            await ApplyAsync(order, request, ct);
            db.ProductionOrderLines.AddRange(order.Lines);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Draft → Released: the factory can start and material can be issued.</summary>
    public async Task<ProductionOrderDto> ReleaseAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            if (order.Status != ProductionOrderStatus.Draft)
                throw new BusinessRuleException($"Only draft orders can be released; {order.Number} is {order.Status}.");
            await ActiveWarehousesAsync(order.RawMaterialWarehouseId, order.WipWarehouseId, order.FinishedGoodsWarehouseId, ct);
            order.Status = ProductionOrderStatus.Released;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Only while nothing has been produced and nothing is left in WIP (return issued material first).</summary>
    public async Task<ProductionOrderDto> CancelAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            if (order.Status is ProductionOrderStatus.Completed or ProductionOrderStatus.Cancelled)
                throw new BusinessRuleException($"{order.Number} is {order.Status} and can't be cancelled.");
            if (order.ProducedQuantity > 0)
                throw new BusinessRuleException($"{order.Number} has output received. Complete it instead.");
            if (order.Lines.Any(l => InWip(l) > 0))
                throw new BusinessRuleException($"{order.Number} still has material on the factory floor. Return it to the store first.");
            order.Status = ProductionOrderStatus.Cancelled;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    // ---------- factory floor ----------

    public async Task<ProductionOrderDto> IssueAsync(Guid id, IssueMaterialRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            EnsureRunning(order, "Material can't be issued");
            var components = await ComponentsAsync(order, ct);

            // Default: everything still needed for the planned quantity.
            var requested = request.Lines is { } lines
                ? Group(order, lines)
                : order.Lines.Select(l => (Line: l, Quantity: StillToIssue(l, order, components[l.ComponentId])))
                    .Where(x => x.Quantity > 0).ToList();
            if (requested.Count == 0)
                throw new BusinessRuleException($"Everything {order.Number} needs has already been issued. Give lines to issue extra.");

            var entry = NewEntry(order, ProductionEntryType.Issue, request.EntryDate, request.Note);
            var changes = new List<StockChange>();
            foreach (var (line, quantity) in requested)
            {
                var component = components[line.ComponentId];
                PurchaseSupport.CheckWholeNumber(component, quantity);
                var value = LineAmounts.Round(quantity * component.CostPrice);

                line.IssuedQuantity += quantity;
                line.IssuedValue += value;
                AddEntryLine(entry, line, quantity, value);
                changes.Add(new StockChange(line.ComponentId, order.RawMaterialWarehouseId, -quantity, StockMovementType.ProductionIssue, component.CostPrice));
                changes.Add(new StockChange(line.ComponentId, order.WipWarehouseId, quantity, StockMovementType.ProductionIssue, component.CostPrice));
            }

            entry.Value = entry.Lines.Sum(l => l.Value);
            order.Status = ProductionOrderStatus.InProgress;
            await SaveEntryAsync(entry, changes, $"{order.Number}: material issued", ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    public async Task<ProductionOrderDto> ReturnAsync(Guid id, ReturnMaterialRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            EnsureRunning(order, "Material can't be returned");
            var components = await ComponentsAsync(order, ct);

            var entry = NewEntry(order, ProductionEntryType.Return, request.EntryDate, request.Note);
            var changes = new List<StockChange>();
            foreach (var (line, quantity) in Group(order, request.Lines))
            {
                var component = components[line.ComponentId];
                PurchaseSupport.CheckWholeNumber(component, quantity);
                var inWip = InWip(line);
                if (quantity > inWip)
                    throw new BusinessRuleException(
                        $"Only {inWip:0.###} {component.Unit.Symbol} of '{component.Name}' is on the factory floor for {order.Number}.");

                var value = TakeFromWip(line, quantity);
                line.ReturnedQuantity += quantity;
                line.ReturnedValue += value;
                AddEntryLine(entry, line, quantity, value);
                var unitCost = UnitCost(value, quantity);
                changes.Add(new StockChange(line.ComponentId, order.WipWarehouseId, -quantity, StockMovementType.ProductionReturn, unitCost));
                changes.Add(new StockChange(line.ComponentId, order.RawMaterialWarehouseId, quantity, StockMovementType.ProductionReturn, unitCost));
            }

            entry.Value = entry.Lines.Sum(l => l.Value);
            await SaveEntryAsync(entry, changes, $"{order.Number}: unused material returned", ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    public async Task<ProductionOrderDto> RecordOutputAsync(Guid id, RecordOutputRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            EnsureRunning(order, "Output can't be received");
            var components = await ComponentsAsync(order, ct);
            var product = await db.Products.AsNoTracking().Include(p => p.Unit).FirstAsync(p => p.Id == order.ProductId, ct);

            var quantity = request.Quantity;
            PurchaseSupport.CheckWholeNumber(product, quantity);
            var remaining = order.PlannedQuantity - order.ProducedQuantity;
            if (quantity > remaining)
                throw new BusinessRuleException(
                    $"Only {remaining:0.###} {product.Unit.Symbol} of {order.Number} is left to produce. Start a new production order for more.");

            var producedAfter = order.ProducedQuantity + quantity;
            var entry = NewEntry(order, ProductionEntryType.Output, request.EntryDate, request.Note);
            var changes = new List<StockChange>();

            // Use up each component: the standard for everything produced so far, minus what was already used.
            var shortages = new List<string>();
            var consumption = new List<(ProductionOrderLine Line, decimal Quantity)>();
            foreach (var line in order.Lines)
            {
                var component = components[line.ComponentId];
                var needed = Standard(line, producedAfter, component) - line.ConsumedQuantity;
                if (needed <= 0) continue;
                var inWip = InWip(line);
                if (needed > inWip)
                    shortages.Add($"'{component.Name}': {needed:0.###} {component.Unit.Symbol} needed, {inWip:0.###} on the floor");
                consumption.Add((line, needed));
            }
            if (shortages.Count > 0)
                throw new BusinessRuleException(
                    $"Not enough material issued to {order.Number} for {quantity:0.###} {product.Unit.Symbol}. Issue more of " +
                    string.Join("; ", shortages) + ".");

            foreach (var (line, needed) in consumption)
            {
                var value = TakeFromWip(line, needed);
                line.ConsumedQuantity += needed;
                line.ConsumedValue += value;
                AddEntryLine(entry, line, needed, value);
                changes.Add(new StockChange(line.ComponentId, order.WipWarehouseId, -needed, StockMovementType.ProductionConsumption, UnitCost(value, needed)));
            }

            var material = entry.Lines.Sum(l => l.Value);
            var outputValue = material
                              + LineAmounts.Round(order.LabourCostPerUnit * quantity)
                              + LineAmounts.Round(order.OverheadCostPerUnit * quantity);

            // Average cost first, while the new units aren't counted as on hand yet.
            await averageCost.UpdateAsync([new CostedReceipt(order.ProductId, quantity, outputValue)], ct);
            changes.Add(new StockChange(order.ProductId, order.FinishedGoodsWarehouseId, quantity, StockMovementType.ProductionOutput, UnitCost(outputValue, quantity)));

            entry.OutputQuantity = quantity;
            entry.Value = outputValue;
            order.ProducedQuantity = producedAfter;
            order.OutputValue += outputValue;
            order.Status = ProductionOrderStatus.InProgress;
            await SaveEntryAsync(entry, changes, $"{order.Number}: {quantity:0.###} {product.Unit.Symbol} produced", ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Closes the order. Whatever is still in WIP for it is written off as wastage.</summary>
    public async Task<ProductionOrderDto> CompleteAsync(Guid id, CompleteProductionRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var order = await LockAndLoadAsync(id, ct);
            EnsureRunning(order, "It can't be completed");
            if (order.ProducedQuantity == 0)
                throw new BusinessRuleException($"Nothing has been produced on {order.Number}. Return the material and cancel it instead.");
            var components = await ComponentsAsync(order, ct);

            var leftovers = order.Lines.Where(l => InWip(l) > 0).ToList();
            if (leftovers.Count > 0)
            {
                var entry = NewEntry(order, ProductionEntryType.WriteOff, request.EntryDate, request.Note ?? "Leftover written off as wastage on completion");
                var changes = new List<StockChange>();
                foreach (var line in leftovers)
                {
                    var quantity = InWip(line);
                    var value = TakeFromWip(line, quantity);
                    line.WrittenOffQuantity += quantity;
                    line.WrittenOffValue += value;
                    AddEntryLine(entry, line, quantity, value);
                    changes.Add(new StockChange(line.ComponentId, order.WipWarehouseId, -quantity, StockMovementType.ProductionWastage, UnitCost(value, quantity)));
                }
                entry.Value = entry.Lines.Sum(l => l.Value);
                db.ProductionEntries.Add(entry);
                await stock.ApplyAsync(changes, EntryReference, entry.Id, $"{order.Number}: wastage written off", ct);
            }

            order.Status = ProductionOrderStatus.Completed;
            order.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);

        return await GetAsync(id, ct);
    }

    // ---------- reading ----------

    public async Task<PagedResult<ProductionOrderSummaryDto>> ListAsync(ProductionOrderQuery query, CancellationToken ct)
    {
        var orders = db.ProductionOrders.AsNoTracking();
        if (query.Status is { } status) orders = orders.Where(o => o.Status == status);
        if (query.ProductId is { } productId) orders = orders.Where(o => o.ProductId == productId);
        if (query.SalesOrderId is { } salesOrderId) orders = orders.Where(o => o.SalesOrderId == salesOrderId);
        if (query.From is { } from) orders = orders.Where(o => o.StartDate >= from);
        if (query.To is { } to) orders = orders.Where(o => o.StartDate <= to);
        if (Search.Pattern(query.Search) is { } pattern)
            orders = orders.Where(o =>
                EF.Functions.ILike(o.Number, pattern, Search.Escape) ||
                EF.Functions.ILike(o.Product.Name, pattern, Search.Escape) ||
                EF.Functions.ILike(o.Product.Sku, pattern, Search.Escape));

        var total = await orders.CountAsync(ct);
        var items = await orders
            .OrderByDescending(o => o.StartDate).ThenByDescending(o => o.Number)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(o => new ProductionOrderSummaryDto(
                o.Id, o.Number, o.Status, o.ProductId, o.Product.Sku, o.Product.Name,
                o.PlannedQuantity, o.ProducedQuantity, o.StartDate, o.DueDate,
                o.SalesOrder != null ? o.SalesOrder.Number : null, o.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<ProductionOrderSummaryDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<ProductionOrderDto> GetAsync(Guid id, CancellationToken ct)
    {
        var o = await db.ProductionOrders.AsNoTracking()
                    .Include(x => x.Product).ThenInclude(p => p.Unit)
                    .Include(x => x.BillOfMaterials).Include(x => x.SalesOrder)
                    .Include(x => x.RawMaterialWarehouse).Include(x => x.WipWarehouse).Include(x => x.FinishedGoodsWarehouse)
                    .Include(x => x.Lines).ThenInclude(l => l.Component).ThenInclude(p => p.Unit)
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Production order not found.");

        var entries = await db.ProductionEntries.AsNoTracking()
            .Include(e => e.Lines).ThenInclude(l => l.Component)
            .Where(e => e.ProductionOrderId == id)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id)
            .AsSplitQuery()
            .ToListAsync(ct);
        var userIds = entries.Select(e => e.CreatedByUserId).Append(o.CreatedByUserId).Where(u => u != null).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => (Guid?)u.Id, u => u.FullName, ct);

        var lines = o.Lines.OrderBy(l => l.LineNumber).Select(l => ToLineDto(l, o)).ToList();
        var labour = LineAmounts.Round(o.LabourCostPerUnit * o.ProducedQuantity);
        var overhead = LineAmounts.Round(o.OverheadCostPerUnit * o.ProducedQuantity);

        return new ProductionOrderDto(
            o.Id, o.Number, o.Status, o.ProductId, o.Product.Sku, o.Product.Name, o.Product.Unit.Symbol,
            o.BillOfMaterialsId, o.BillOfMaterials?.Code, o.SalesOrderId, o.SalesOrder?.Number,
            o.RawMaterialWarehouseId, o.RawMaterialWarehouse.Name,
            o.WipWarehouseId, o.WipWarehouse.Name,
            o.FinishedGoodsWarehouseId, o.FinishedGoodsWarehouse.Name,
            o.PlannedQuantity, o.ProducedQuantity, o.PlannedQuantity - o.ProducedQuantity,
            o.StartDate, o.DueDate, o.Notes,
            o.LabourCostPerUnit, o.OverheadCostPerUnit,
            o.Lines.Sum(l => l.ConsumedValue + l.WrittenOffValue), labour, overhead, o.Lines.Sum(l => l.WrittenOffValue),
            o.OutputValue, o.ProducedQuantity > 0 ? Math.Round(o.OutputValue / o.ProducedQuantity, 2, MidpointRounding.AwayFromZero) : null,
            o.CompletedAt, users.GetValueOrDefault(o.CreatedByUserId), o.CreatedAt,
            lines,
            entries.Select(e => new ProductionEntryDto(
                e.Id, e.Type, e.EntryDate, e.OutputQuantity, e.Value, e.Note, users.GetValueOrDefault(e.CreatedByUserId), e.CreatedAt,
                e.Lines.Select(l => new ProductionEntryLineDto(l.ComponentId, l.Component.Sku, l.Component.Name, l.Quantity, l.Value)).ToList()))
                .ToList());
    }

    /// <summary>Wastage figures for one line, for what has been produced so far.</summary>
    internal static ProductionOrderLineDto ToLineDto(ProductionOrderLine l, ProductionOrder o)
    {
        var allowsDecimals = l.Component.Unit.AllowsDecimals;
        var planned = Round(l.QuantityPerUnit * o.PlannedQuantity * (1 + l.WastagePercent / 100), allowsDecimals);
        var standard = Math.Round(l.QuantityPerUnit * o.ProducedQuantity, 3, MidpointRounding.AwayFromZero);
        var expected = Math.Round(standard * l.WastagePercent / 100, 3, MidpointRounding.AwayFromZero);
        var used = l.ConsumedQuantity + l.WrittenOffQuantity;
        var wastage = used - standard;

        return new ProductionOrderLineDto(
            l.Id, l.LineNumber, l.ComponentId, l.Component.Sku, l.Component.Name, l.Component.Unit.Symbol,
            l.QuantityPerUnit, l.WastagePercent,
            planned, Math.Max(0, planned - (l.IssuedQuantity - l.ReturnedQuantity)),
            l.IssuedQuantity, l.ReturnedQuantity, l.ConsumedQuantity, l.WrittenOffQuantity, InWip(l),
            l.IssuedValue, l.ReturnedValue, l.ConsumedValue, l.WrittenOffValue,
            standard, expected, used, wastage,
            standard > 0 ? Math.Round(wastage / standard * 100, 2, MidpointRounding.AwayFromZero) : null,
            l.WrittenOffQuantity > 0);
    }

    // ---------- internals ----------

    private async Task ApplyAsync(ProductionOrder order, SaveProductionOrderRequest request, CancellationToken ct)
    {
        var bom = request.BillOfMaterialsId is { } bomId
            ? await db.BillsOfMaterials.AsNoTracking().Include(b => b.Lines).FirstOrDefaultAsync(b => b.Id == bomId, ct)
              ?? throw new BusinessRuleException("Bill of materials not found.")
            : await db.BillsOfMaterials.AsNoTracking().Include(b => b.Lines)
                  .FirstOrDefaultAsync(b => b.ProductId == request.ProductId && b.IsDefault && b.IsActive, ct)
              ?? throw new BusinessRuleException("This product has no active default bill of materials. Create one first.");
        if (!bom.IsActive)
            throw new BusinessRuleException($"{bom.Code} is inactive.");
        if (request.ProductId is { } productId && productId != bom.ProductId)
            throw new BusinessRuleException($"{bom.Code} is the recipe for a different product.");

        var product = await db.Products.AsNoTracking().Include(p => p.Unit).FirstAsync(p => p.Id == bom.ProductId, ct);
        if (!product.IsActive)
            throw new BusinessRuleException($"'{product.Name}' is inactive.");
        PurchaseSupport.CheckWholeNumber(product, request.PlannedQuantity);

        await ActiveWarehousesAsync(request.RawMaterialWarehouseId, request.WipWarehouseId, request.FinishedGoodsWarehouseId, ct);

        if (request.SalesOrderId is { } salesOrderId)
        {
            var salesOrder = await db.SalesOrders.AsNoTracking().FirstOrDefaultAsync(s => s.Id == salesOrderId, ct)
                             ?? throw new BusinessRuleException("Sales order not found.");
            if (salesOrder.Status is SalesOrderStatus.Cancelled)
                throw new BusinessRuleException($"Sales order {salesOrder.Number} is cancelled.");
        }

        order.ProductId = bom.ProductId;
        order.BillOfMaterialsId = bom.Id;
        order.SalesOrderId = request.SalesOrderId;
        order.RawMaterialWarehouseId = request.RawMaterialWarehouseId;
        order.WipWarehouseId = request.WipWarehouseId;
        order.FinishedGoodsWarehouseId = request.FinishedGoodsWarehouseId;
        order.PlannedQuantity = request.PlannedQuantity;
        order.StartDate = request.StartDate ?? PartyLedgerService.Today;
        order.DueDate = request.DueDate;
        if (order.DueDate < order.StartDate)
            throw new BusinessRuleException("Due date can't be before the start date.");
        order.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        order.LabourCostPerUnit = bom.LabourCostPerUnit;
        order.OverheadCostPerUnit = bom.OverheadCostPerUnit;

        foreach (var l in bom.Lines.OrderBy(l => l.LineNumber))
        {
            order.Lines.Add(new ProductionOrderLine
            {
                LineNumber = l.LineNumber,
                ComponentId = l.ComponentId,
                QuantityPerUnit = Math.Round(l.Quantity / bom.OutputQuantity, 6, MidpointRounding.AwayFromZero),
                WastagePercent = l.WastagePercent,
            });
        }
    }

    private async Task ActiveWarehousesAsync(Guid raw, Guid wip, Guid finished, CancellationToken ct)
    {
        if (wip == raw || wip == finished)
            throw new BusinessRuleException("The WIP (factory floor) warehouse must differ from the raw material and finished goods warehouses.");
        var ids = new[] { raw, wip, finished }.Distinct().ToList();
        var warehouses = await db.Warehouses.AsNoTracking().Where(w => ids.Contains(w.Id)).ToListAsync(ct);
        if (warehouses.Count != ids.Count)
            throw new BusinessRuleException("Warehouse not found.");
        if (warehouses.FirstOrDefault(w => !w.IsActive) is { } inactive)
            throw new BusinessRuleException($"Warehouse '{inactive.Name}' is inactive.");
    }

    private async Task<Dictionary<Guid, Product>> ComponentsAsync(ProductionOrder order, CancellationToken ct)
    {
        var ids = order.Lines.Select(l => l.ComponentId).Distinct().ToList();
        return await db.Products.AsNoTracking().Include(p => p.Unit).Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
    }

    private static List<(ProductionOrderLine Line, decimal Quantity)> Group(ProductionOrder order, IEnumerable<ProductionMaterialLine> lines) =>
        lines.GroupBy(l => l.ProductionOrderLineId)
            .Select(g => (order.Lines.FirstOrDefault(l => l.Id == g.Key)
                          ?? throw new BusinessRuleException($"Line {g.Key} is not on {order.Number}."),
                          g.Sum(l => l.Quantity)))
            .ToList();

    private static void EnsureRunning(ProductionOrder order, string action)
    {
        if (order.Status is not (ProductionOrderStatus.Released or ProductionOrderStatus.InProgress))
            throw new BusinessRuleException(order.Status == ProductionOrderStatus.Draft
                ? $"{order.Number} is still a draft. Release it first."
                : $"{order.Number} is {order.Status}. {action}.");
    }

    /// <summary>Component needed for n finished units including expected wastage. Whole-unit components round up.</summary>
    private static decimal Standard(ProductionOrderLine line, decimal units, Product component) =>
        Round(line.QuantityPerUnit * units * (1 + line.WastagePercent / 100), component.Unit.AllowsDecimals);

    private static decimal StillToIssue(ProductionOrderLine line, ProductionOrder order, Product component) =>
        Math.Max(0, Standard(line, order.PlannedQuantity, component) - (line.IssuedQuantity - line.ReturnedQuantity));

    private static decimal Round(decimal quantity, bool allowsDecimals) =>
        allowsDecimals
            ? Math.Round(quantity, 3, MidpointRounding.AwayFromZero)
            : Math.Ceiling(Math.Round(quantity, 6, MidpointRounding.AwayFromZero));

    internal static decimal InWip(ProductionOrderLine l) =>
        l.IssuedQuantity - l.ReturnedQuantity - l.ConsumedQuantity - l.WrittenOffQuantity;

    private static decimal WipValue(ProductionOrderLine l) =>
        l.IssuedValue - l.ReturnedValue - l.ConsumedValue - l.WrittenOffValue;

    /// <summary>Value of taking this much out of the order's WIP, at the average cost of what is there. Taking all of it takes all the value, so no paisa is left behind.</summary>
    private static decimal TakeFromWip(ProductionOrderLine line, decimal quantity)
    {
        var inWip = InWip(line);
        var value = WipValue(line);
        return quantity >= inWip ? value : LineAmounts.Round(value * quantity / inWip);
    }

    private static decimal UnitCost(decimal value, decimal quantity) =>
        Math.Round(value / quantity, 4, MidpointRounding.AwayFromZero);

    private ProductionEntry NewEntry(ProductionOrder order, ProductionEntryType type, DateOnly? date, string? note) => new()
    {
        ProductionOrderId = order.Id,
        Type = type,
        EntryDate = date ?? PartyLedgerService.Today,
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        CreatedByUserId = currentUser.UserId,
    };

    private static void AddEntryLine(ProductionEntry entry, ProductionOrderLine line, decimal quantity, decimal value) =>
        entry.Lines.Add(new ProductionEntryLine
        {
            ProductionOrderLineId = line.Id,
            ComponentId = line.ComponentId,
            Quantity = quantity,
            Value = value,
        });

    private async Task SaveEntryAsync(ProductionEntry entry, List<StockChange> changes, string note, CancellationToken ct)
    {
        db.ProductionEntries.Add(entry);
        // StockService saves the context too, so the order, entry and movements commit together.
        await stock.ApplyAsync(changes, EntryReference, entry.Id, note, ct);
        await db.SaveChangesAsync(ct);
    }

    private async Task<ProductionOrder> LockAndLoadAsync(Guid id, CancellationToken ct)
    {
        await db.LockRowAsync(OrdersTable, id, currentUser.TenantId ?? throw new UnauthorizedException("Not signed in."), ct);
        return await db.ProductionOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == id, ct)
               ?? throw new NotFoundException("Production order not found.");
    }
}

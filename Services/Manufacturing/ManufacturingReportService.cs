using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Manufacturing;

/// <summary>Reports across production orders.</summary>
public sealed class ManufacturingReportService(AppDbContext db)
{
    /// <summary>
    /// Material used against what the BOMs allow, per component, over completed orders.
    /// Excess = written off at completion: lost beyond BOM quantity + expected wastage.
    /// Sorted by excess value, so the biggest leaks come first.
    /// </summary>
    public async Task<IReadOnlyList<WastageReportRowDto>> WastageAsync(WastageReportQuery query, CancellationToken ct)
    {
        if (query.From is not null && query.To is not null && query.From > query.To)
            throw new BusinessRuleException("'from' must be on or before 'to'.");

        var orders = db.ProductionOrders.AsNoTracking().Where(o => o.Status == ProductionOrderStatus.Completed);
        if (query.From is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            orders = orders.Where(o => o.CompletedAt >= start);
        }
        if (query.To is { } to)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            orders = orders.Where(o => o.CompletedAt < end);
        }
        if (query.ProductId is { } productId) orders = orders.Where(o => o.ProductId == productId);

        var loaded = await orders
            .Include(o => o.Lines).ThenInclude(l => l.Component).ThenInclude(p => p.Unit)
            .AsSplitQuery()
            .ToListAsync(ct);

        var rows = loaded
            .SelectMany(o => o.Lines.Select(l => (Order: o, Line: l, Dto: ProductionOrderService.ToLineDto(l, o))))
            .Where(x => query.ComponentId is null || x.Line.ComponentId == query.ComponentId)
            .GroupBy(x => x.Line.ComponentId)
            .Select(g =>
            {
                var component = g.First().Line.Component;
                var standard = g.Sum(x => x.Dto.StandardQuantity);
                var expected = g.Sum(x => x.Dto.ExpectedWastage);
                var used = g.Sum(x => x.Dto.ActualUsed);
                var wastage = used - standard;
                return new WastageReportRowDto(
                    component.Id, component.Sku, component.Name, component.Unit.Symbol,
                    g.Select(x => x.Order.Id).Distinct().Count(),
                    standard, expected, used, wastage,
                    standard > 0 ? Math.Round(expected / standard * 100, 2, MidpointRounding.AwayFromZero) : 0,
                    standard > 0 ? Math.Round(wastage / standard * 100, 2, MidpointRounding.AwayFromZero) : null,
                    g.Sum(x => x.Line.WrittenOffQuantity),
                    g.Sum(x => x.Line.WrittenOffValue));
            })
            .OrderByDescending(r => r.ExcessValue).ThenBy(r => r.Name)
            .ToList();

        return rows;
    }
}

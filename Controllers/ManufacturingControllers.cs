using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Manufacturing;
using ClearwaterERP.Api.Services.Subscriptions;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>Bills of materials: what goes into one finished product, with expected wastage. Pro plan.</summary>
[ApiController]
[Route("api/manufacturing/boms")]
[Tags("Manufacturing")]
[RequiresFeature(PlanFeature.Manufacturing)]
public class BillsOfMaterialsController(BillOfMaterialsService boms) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.ManufacturingView)]
    public async Task<ActionResult<PagedResult<BomSummaryDto>>> List([FromQuery] BomQuery query, CancellationToken ct) =>
        Ok(await boms.ListAsync(query, ct));

    /// <summary>Includes estimated cost per unit at today's component costs, and the margin against the sale price.</summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.ManufacturingView)]
    public async Task<ActionResult<BomDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await boms.GetAsync(id, ct));

    [HttpPost]
    [HasPermission(Permissions.ManufacturingManage)]
    public async Task<ActionResult<BomDto>> Create(SaveBomRequest request, CancellationToken ct)
    {
        var bom = await boms.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = bom.Id }, bom);
    }

    /// <summary>Production orders already created keep their own copy of the lines.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.ManufacturingManage)]
    public async Task<ActionResult<BomDto>> Update(Guid id, SaveBomRequest request, CancellationToken ct) =>
        Ok(await boms.UpdateAsync(id, request, ct));

    /// <summary>Only BOMs never used by a production order. Deactivate used ones instead.</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.ManufacturingManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await boms.DeleteAsync(id, ct);
        return NoContent();
    }
}

/// <summary>
/// Production orders (job cards): raw material store → WIP → finished goods. Pro plan.
/// Planning needs manufacturing.manage; moving material and receiving output needs manufacturing.produce.
/// </summary>
[ApiController]
[Route("api/manufacturing/orders")]
[Tags("Manufacturing")]
[RequiresFeature(PlanFeature.Manufacturing)]
public class ProductionOrdersController(ProductionOrderService orders) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.ManufacturingView)]
    public async Task<ActionResult<PagedResult<ProductionOrderSummaryDto>>> List([FromQuery] ProductionOrderQuery query, CancellationToken ct) =>
        Ok(await orders.ListAsync(query, ct));

    /// <summary>Includes per-component issued / used / wastage figures, the cost build-up and the full history.</summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.ManufacturingView)]
    public async Task<ActionResult<ProductionOrderDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await orders.GetAsync(id, ct));

    /// <summary>Creates a draft with the next PRD- number, copying the BOM's lines.</summary>
    [HttpPost]
    [HasPermission(Permissions.ManufacturingManage)]
    public async Task<ActionResult<ProductionOrderDto>> Create(SaveProductionOrderRequest request, CancellationToken ct)
    {
        var order = await orders.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = order.Id }, order);
    }

    /// <summary>Drafts only.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.ManufacturingManage)]
    public async Task<ActionResult<ProductionOrderDto>> Update(Guid id, SaveProductionOrderRequest request, CancellationToken ct) =>
        Ok(await orders.UpdateAsync(id, request, ct));

    /// <summary>Draft → Released.</summary>
    [HttpPost("{id:guid}/release")]
    [HasPermission(Permissions.ManufacturingManage)]
    public async Task<ActionResult<ProductionOrderDto>> Release(Guid id, CancellationToken ct) =>
        Ok(await orders.ReleaseAsync(id, ct));

    /// <summary>Only when nothing was produced and nothing is left on the factory floor.</summary>
    [HttpPost("{id:guid}/cancel")]
    [HasPermission(Permissions.ManufacturingManage)]
    public async Task<ActionResult<ProductionOrderDto>> Cancel(Guid id, CancellationToken ct) =>
        Ok(await orders.CancelAsync(id, ct));

    /// <summary>Raw material store → WIP. Without lines, issues everything still needed (BOM + expected wastage).</summary>
    [HttpPost("{id:guid}/issue")]
    [HasPermission(Permissions.ManufacturingProduce)]
    public async Task<ActionResult<ProductionOrderDto>> Issue(Guid id, IssueMaterialRequest request, CancellationToken ct) =>
        Ok(await orders.IssueAsync(id, request, ct));

    /// <summary>Unused material WIP → raw material store.</summary>
    [HttpPost("{id:guid}/return")]
    [HasPermission(Permissions.ManufacturingProduce)]
    public async Task<ActionResult<ProductionOrderDto>> Return(Guid id, ReturnMaterialRequest request, CancellationToken ct) =>
        Ok(await orders.ReturnAsync(id, request, ct));

    /// <summary>Finished units into the finished goods warehouse; components used up from WIP. Can be partial.</summary>
    [HttpPost("{id:guid}/output")]
    [HasPermission(Permissions.ManufacturingProduce)]
    public async Task<ActionResult<ProductionOrderDto>> Output(Guid id, RecordOutputRequest request, CancellationToken ct) =>
        Ok(await orders.RecordOutputAsync(id, request, ct));

    /// <summary>Closes the order; anything still in WIP for it is written off as wastage. Return good leftovers first.</summary>
    [HttpPost("{id:guid}/complete")]
    [HasPermission(Permissions.ManufacturingProduce)]
    public async Task<ActionResult<ProductionOrderDto>> Complete(Guid id, CompleteProductionRequest request, CancellationToken ct) =>
        Ok(await orders.CompleteAsync(id, request, ct));
}

[ApiController]
[Route("api/manufacturing/reports")]
[Tags("Manufacturing")]
[RequiresFeature(PlanFeature.Manufacturing)]
public class ManufacturingReportsController(ManufacturingReportService reports) : ControllerBase
{
    /// <summary>Material used vs. what the BOMs allow, per component, over completed orders. Biggest excess first.</summary>
    [HttpGet("wastage")]
    [HasPermission(Permissions.ManufacturingView)]
    public async Task<ActionResult<IReadOnlyList<WastageReportRowDto>>> Wastage([FromQuery] WastageReportQuery query, CancellationToken ct) =>
        Ok(await reports.WastageAsync(query, ct));
}

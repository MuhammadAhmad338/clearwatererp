using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Services.Sales;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>Sales orders (e.g. an Army tender). They don't change stock or balances; deliver with challans, bill with invoices.</summary>
[ApiController]
[Route("api/sales/orders")]
[Tags("Sales")]
public class SalesOrdersController(SalesOrderService orders) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.SalesView)]
    public async Task<ActionResult<PagedResult<SalesOrderSummaryDto>>> List([FromQuery] SalesOrderQuery query, CancellationToken ct) =>
        Ok(await orders.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.SalesView)]
    public async Task<ActionResult<SalesOrderDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await orders.GetAsync(id, ct));

    /// <summary>Creates a draft order with the next SO- number.</summary>
    [HttpPost]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<SalesOrderDto>> Create(SaveSalesOrderRequest request, CancellationToken ct)
    {
        var order = await orders.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = order.Id }, order);
    }

    /// <summary>Drafts only.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<SalesOrderDto>> Update(Guid id, SaveSalesOrderRequest request, CancellationToken ct) =>
        Ok(await orders.UpdateAsync(id, request, ct));

    /// <summary>Draft → Confirmed.</summary>
    [HttpPost("{id:guid}/confirm")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<SalesOrderDto>> Confirm(Guid id, CancellationToken ct) =>
        Ok(await orders.ConfirmAsync(id, ct));

    /// <summary>Only when nothing has been delivered or invoiced.</summary>
    [HttpPost("{id:guid}/cancel")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<SalesOrderDto>> Cancel(Guid id, CancellationToken ct) =>
        Ok(await orders.CancelAsync(id, ct));

    /// <summary>Partly delivered and the rest won't go.</summary>
    [HttpPost("{id:guid}/close")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<SalesOrderDto>> Close(Guid id, CancellationToken ct) =>
        Ok(await orders.CloseAsync(id, ct));

    /// <summary>Creates a draft challan for everything pending delivery. Lower the quantities for a partial dispatch, then post.</summary>
    [HttpPost("{id:guid}/challan")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<DeliveryChallanDto>> CreateChallan(Guid id, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await orders.CreateChallanAsync(id, ct));

    /// <summary>Creates a draft invoice that delivers and bills everything pending delivery (no challan).</summary>
    [HttpPost("{id:guid}/invoice")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<SalesInvoiceDto>> CreateInvoice(Guid id, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await orders.CreateInvoiceAsync(id, ct));
}

/// <summary>Delivery challans / gate passes. Posting takes stock out and counts it as delivered on the order.</summary>
[ApiController]
[Route("api/sales/challans")]
[Tags("Sales")]
public class DeliveryChallansController(DeliveryChallanService challans, SalesInvoiceService invoices) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.SalesView)]
    public async Task<ActionResult<PagedResult<DeliveryChallanSummaryDto>>> List([FromQuery] DeliveryChallanQuery query, CancellationToken ct) =>
        Ok(await challans.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.SalesView)]
    public async Task<ActionResult<DeliveryChallanDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await challans.GetAsync(id, ct));

    /// <summary>post: false saves a draft (needs sales.manage). post: true also posts it (needs sales.dispatch too).</summary>
    [HttpPost]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<DeliveryChallanDto>> Create(SaveDeliveryChallanRequest request, CancellationToken ct)
    {
        if (request.Post && !User.HasClaim(Permissions.ClaimType, Permissions.SalesDispatch)) return Forbid();
        var challan = await challans.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = challan.Id }, challan);
    }

    /// <summary>Drafts only.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<DeliveryChallanDto>> Update(Guid id, SaveDeliveryChallanRequest request, CancellationToken ct)
    {
        if (request.Post && !User.HasClaim(Permissions.ClaimType, Permissions.SalesDispatch)) return Forbid();
        return Ok(await challans.UpdateAsync(id, request, ct));
    }

    /// <summary>Drafts only. Posted challans are voided instead.</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await challans.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/post")]
    [HasPermission(Permissions.SalesDispatch)]
    public async Task<ActionResult<DeliveryChallanDto>> Post(Guid id, CancellationToken ct) =>
        Ok(await challans.PostAsync(id, ct));

    /// <summary>Puts the stock back. Not allowed once anything on it was invoiced.</summary>
    [HttpPost("{id:guid}/void")]
    [HasPermission(Permissions.SalesDispatch)]
    public async Task<ActionResult<DeliveryChallanDto>> Void(Guid id, VoidSalesDocumentRequest request, CancellationToken ct) =>
        Ok(await challans.VoidAsync(id, request, ct));

    /// <summary>
    /// Creates a draft invoice for everything on this challan not yet invoiced, priced from the order (or the product's sale price).
    /// Withholding tax and retention percentages are copied from the order.
    /// </summary>
    [HttpPost("{id:guid}/invoice")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<SalesInvoiceDto>> CreateInvoice(Guid id, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await invoices.CreateFromChallanAsync(id, ct));
}

/// <summary>
/// Sales invoices. Posting adds to the customer's balance (minus withholding tax deducted at source),
/// takes out stock not already sent on a challan, and records cost of goods sold.
/// </summary>
[ApiController]
[Route("api/sales/invoices")]
[Tags("Sales")]
public class SalesInvoicesController(SalesInvoiceService invoices) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.SalesView)]
    public async Task<ActionResult<PagedResult<SalesInvoiceSummaryDto>>> List([FromQuery] SalesInvoiceQuery query, CancellationToken ct) =>
        Ok(await invoices.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.SalesView)]
    public async Task<ActionResult<SalesInvoiceDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await invoices.GetAsync(id, ct));

    /// <summary>post: false saves a draft (needs sales.manage). post: true also posts it (needs sales.post too).</summary>
    [HttpPost]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<SalesInvoiceDto>> Create(SaveSalesInvoiceRequest request, CancellationToken ct)
    {
        if (request.Post && !User.HasClaim(Permissions.ClaimType, Permissions.SalesPost)) return Forbid();
        var invoice = await invoices.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = invoice.Id }, invoice);
    }

    /// <summary>Drafts only.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<ActionResult<SalesInvoiceDto>> Update(Guid id, SaveSalesInvoiceRequest request, CancellationToken ct)
    {
        if (request.Post && !User.HasClaim(Permissions.ClaimType, Permissions.SalesPost)) return Forbid();
        return Ok(await invoices.UpdateAsync(id, request, ct));
    }

    /// <summary>Drafts only. Posted invoices are voided instead.</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.SalesManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await invoices.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/post")]
    [HasPermission(Permissions.SalesPost)]
    public async Task<ActionResult<SalesInvoiceDto>> Post(Guid id, CancellationToken ct) =>
        Ok(await invoices.PostAsync(id, ct));

    /// <summary>Reverses stock, challan and order quantities, and the customer balance. Not allowed once goods were returned.</summary>
    [HttpPost("{id:guid}/void")]
    [HasPermission(Permissions.SalesPost)]
    public async Task<ActionResult<SalesInvoiceDto>> Void(Guid id, VoidSalesDocumentRequest request, CancellationToken ct) =>
        Ok(await invoices.VoidAsync(id, request, ct));
}

/// <summary>Goods returned by customers against posted invoices.</summary>
[ApiController]
[Route("api/sales/returns")]
[Tags("Sales")]
public class SalesReturnsController(SalesReturnService returns) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.SalesView)]
    public async Task<ActionResult<PagedResult<SalesReturnDto>>> List([FromQuery] SalesReturnQuery query, CancellationToken ct) =>
        Ok(await returns.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.SalesView)]
    public async Task<ActionResult<SalesReturnDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await returns.GetAsync(id, ct));

    /// <summary>Brings stock back and reduces what the customer owes. Gets the next SRET- number.</summary>
    [HttpPost]
    [HasPermission(Permissions.SalesPost)]
    public async Task<ActionResult<SalesReturnDto>> Create(CreateSalesReturnRequest request, CancellationToken ct)
    {
        var ret = await returns.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = ret.Id }, ret);
    }
}

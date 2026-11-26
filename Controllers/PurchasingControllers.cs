using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Services.Purchasing;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>Purchase orders. They don't change stock or balances; receive goods with a bill.</summary>
[ApiController]
[Route("api/purchases/orders")]
[Tags("Purchasing")]
public class PurchaseOrdersController(PurchaseOrderService orders) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.PurchasesView)]
    public async Task<ActionResult<PagedResult<PurchaseOrderSummaryDto>>> List([FromQuery] PurchaseOrderQuery query, CancellationToken ct) =>
        Ok(await orders.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.PurchasesView)]
    public async Task<ActionResult<PurchaseOrderDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await orders.GetAsync(id, ct));

    /// <summary>Creates a draft order with the next PO- number.</summary>
    [HttpPost]
    [HasPermission(Permissions.PurchasesManage)]
    public async Task<ActionResult<PurchaseOrderDto>> Create(SavePurchaseOrderRequest request, CancellationToken ct)
    {
        var order = await orders.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = order.Id }, order);
    }

    /// <summary>Drafts only.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.PurchasesManage)]
    public async Task<ActionResult<PurchaseOrderDto>> Update(Guid id, SavePurchaseOrderRequest request, CancellationToken ct) =>
        Ok(await orders.UpdateAsync(id, request, ct));

    /// <summary>Draft → Open.</summary>
    [HttpPost("{id:guid}/approve")]
    [HasPermission(Permissions.PurchasesManage)]
    public async Task<ActionResult<PurchaseOrderDto>> Approve(Guid id, CancellationToken ct) =>
        Ok(await orders.ApproveAsync(id, ct));

    /// <summary>Only when nothing has been received.</summary>
    [HttpPost("{id:guid}/cancel")]
    [HasPermission(Permissions.PurchasesManage)]
    public async Task<ActionResult<PurchaseOrderDto>> Cancel(Guid id, CancellationToken ct) =>
        Ok(await orders.CancelAsync(id, ct));

    /// <summary>Partly received and the rest won't come.</summary>
    [HttpPost("{id:guid}/close")]
    [HasPermission(Permissions.PurchasesManage)]
    public async Task<ActionResult<PurchaseOrderDto>> Close(Guid id, CancellationToken ct) =>
        Ok(await orders.CloseAsync(id, ct));

    /// <summary>Creates a draft bill for everything still outstanding. Check quantities and prices, then post it.</summary>
    [HttpPost("{id:guid}/bill")]
    [HasPermission(Permissions.PurchasesManage)]
    public async Task<ActionResult<PurchaseBillDto>> CreateBill(Guid id, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await orders.CreateBillAsync(id, ct));
}

/// <summary>Supplier bills. Posting brings stock in, adds to the supplier's balance and updates average cost.</summary>
[ApiController]
[Route("api/purchases/bills")]
[Tags("Purchasing")]
public class PurchaseBillsController(PurchaseBillService bills) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.PurchasesView)]
    public async Task<ActionResult<PagedResult<PurchaseBillSummaryDto>>> List([FromQuery] PurchaseBillQuery query, CancellationToken ct) =>
        Ok(await bills.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.PurchasesView)]
    public async Task<ActionResult<PurchaseBillDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await bills.GetAsync(id, ct));

    /// <summary>post: false saves a draft (needs purchases.manage). post: true also posts it (needs purchases.post too).</summary>
    [HttpPost]
    [HasPermission(Permissions.PurchasesManage)]
    public async Task<ActionResult<PurchaseBillDto>> Create(SavePurchaseBillRequest request, CancellationToken ct)
    {
        if (request.Post && !User.HasClaim(Permissions.ClaimType, Permissions.PurchasesPost)) return Forbid();
        var bill = await bills.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = bill.Id }, bill);
    }

    /// <summary>Drafts only.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.PurchasesManage)]
    public async Task<ActionResult<PurchaseBillDto>> Update(Guid id, SavePurchaseBillRequest request, CancellationToken ct)
    {
        if (request.Post && !User.HasClaim(Permissions.ClaimType, Permissions.PurchasesPost)) return Forbid();
        return Ok(await bills.UpdateAsync(id, request, ct));
    }

    /// <summary>Drafts only. Posted bills are voided instead.</summary>
    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.PurchasesManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await bills.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/post")]
    [HasPermission(Permissions.PurchasesPost)]
    public async Task<ActionResult<PurchaseBillDto>> Post(Guid id, CancellationToken ct) =>
        Ok(await bills.PostAsync(id, ct));

    /// <summary>Reverses stock and the supplier balance. Not allowed once goods were returned or the stock is gone.</summary>
    [HttpPost("{id:guid}/void")]
    [HasPermission(Permissions.PurchasesPost)]
    public async Task<ActionResult<PurchaseBillDto>> Void(Guid id, VoidPurchaseBillRequest request, CancellationToken ct) =>
        Ok(await bills.VoidAsync(id, request, ct));
}

/// <summary>Goods returned to suppliers against posted bills.</summary>
[ApiController]
[Route("api/purchases/returns")]
[Tags("Purchasing")]
public class PurchaseReturnsController(PurchaseReturnService returns) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.PurchasesView)]
    public async Task<ActionResult<PagedResult<PurchaseReturnDto>>> List([FromQuery] PurchaseReturnQuery query, CancellationToken ct) =>
        Ok(await returns.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.PurchasesView)]
    public async Task<ActionResult<PurchaseReturnDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await returns.GetAsync(id, ct));

    /// <summary>Takes stock out and reduces what you owe the supplier. Gets the next PRET- number.</summary>
    [HttpPost]
    [HasPermission(Permissions.PurchasesPost)]
    public async Task<ActionResult<PurchaseReturnDto>> Create(CreatePurchaseReturnRequest request, CancellationToken ct)
    {
        var ret = await returns.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = ret.Id }, ret);
    }
}

using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Services.Parties;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>Customers. Balance &gt; 0 means the customer owes you.</summary>
[ApiController]
[Route("api/customers")]
[Tags("Customers")]
public class CustomersController(PartyService parties, PaymentService payments) : ControllerBase
{
    private const PartyType Type = PartyType.Customer;

    [HttpGet]
    [HasPermission(Permissions.CustomersView)]
    public async Task<ActionResult<PagedResult<PartyDto>>> List([FromQuery] PartyQuery query, CancellationToken ct) =>
        Ok(await parties.ListAsync(Type, query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.CustomersView)]
    public async Task<ActionResult<PartyDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await parties.GetAsync(Type, id, ct));

    /// <summary>Leave code empty to auto-number (C-00001). openingBalance: what they owe you today.</summary>
    [HttpPost]
    [HasPermission(Permissions.CustomersManage)]
    public async Task<ActionResult<PartyDto>> Create(CreatePartyRequest request, CancellationToken ct)
    {
        var party = await parties.CreateAsync(Type, request, ct);
        return CreatedAtAction(nameof(Get), new { id = party.Id }, party);
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.CustomersManage)]
    public async Task<ActionResult<PartyDto>> Update(Guid id, UpdatePartyRequest request, CancellationToken ct) =>
        Ok(await parties.UpdateAsync(Type, id, request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.CustomersManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await parties.DeleteAsync(Type, id, ct);
        return NoContent();
    }

    /// <summary>Account statement with running balance. Dates are yyyy-MM-dd; both optional.</summary>
    [HttpGet("{id:guid}/statement")]
    [HasPermission(Permissions.CustomersView)]
    public async Task<ActionResult<StatementDto>> Statement(Guid id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        Ok(await parties.GetStatementAsync(Type, id, from, to, ct));

    /// <summary>Positive amount: customer owes more. Negative: owes less (e.g. write-off, discount).</summary>
    [HttpPost("{id:guid}/adjustments")]
    [HasPermission(Permissions.CustomersPayments)]
    public async Task<ActionResult<PartyDto>> Adjust(Guid id, BalanceAdjustmentRequest request, CancellationToken ct) =>
        Ok(await parties.AdjustBalanceAsync(Type, id, request, ct));

    /// <summary>All customer receipts across customers.</summary>
    [HttpGet("payments")]
    [HasPermission(Permissions.CustomersView)]
    public async Task<ActionResult<PagedResult<PaymentDto>>> AllPayments([FromQuery] PaymentQuery query, CancellationToken ct) =>
        Ok(await payments.ListAsync(Type, query, ct));

    [HttpGet("{id:guid}/payments")]
    [HasPermission(Permissions.CustomersView)]
    public async Task<ActionResult<PagedResult<PaymentDto>>> Payments(Guid id, [FromQuery] PaymentQuery query, CancellationToken ct)
    {
        query.PartyId = id;
        return Ok(await payments.ListAsync(Type, query, ct));
    }

    /// <summary>Record money received from this customer. Gets the next RCPT- number.</summary>
    [HttpPost("{id:guid}/payments")]
    [HasPermission(Permissions.CustomersPayments)]
    public async Task<ActionResult<PaymentDto>> RecordPayment(Guid id, RecordPaymentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await payments.RecordAsync(Type, id, request, ct));

    [HttpPost("{id:guid}/payments/{paymentId:guid}/void")]
    [HasPermission(Permissions.CustomersPayments)]
    public async Task<ActionResult<PaymentDto>> VoidPayment(Guid id, Guid paymentId, VoidPaymentRequest request, CancellationToken ct) =>
        Ok(await payments.VoidAsync(Type, id, paymentId, request, ct));
}

using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Services.Parties;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>Suppliers. Balance &gt; 0 means you owe the supplier.</summary>
[ApiController]
[Route("api/suppliers")]
[Tags("Suppliers")]
public class SuppliersController(PartyService parties, PaymentService payments) : ControllerBase
{
    private const PartyType Type = PartyType.Supplier;

    [HttpGet]
    [HasPermission(Permissions.SuppliersView)]
    public async Task<ActionResult<PagedResult<PartyDto>>> List([FromQuery] PartyQuery query, CancellationToken ct) =>
        Ok(await parties.ListAsync(Type, query, ct));

    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.SuppliersView)]
    public async Task<ActionResult<PartyDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await parties.GetAsync(Type, id, ct));

    /// <summary>Leave code empty to auto-number (S-00001). openingBalance: what you owe them today.</summary>
    [HttpPost]
    [HasPermission(Permissions.SuppliersManage)]
    public async Task<ActionResult<PartyDto>> Create(CreatePartyRequest request, CancellationToken ct)
    {
        var party = await parties.CreateAsync(Type, request, ct);
        return CreatedAtAction(nameof(Get), new { id = party.Id }, party);
    }

    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.SuppliersManage)]
    public async Task<ActionResult<PartyDto>> Update(Guid id, UpdatePartyRequest request, CancellationToken ct) =>
        Ok(await parties.UpdateAsync(Type, id, request, ct));

    [HttpDelete("{id:guid}")]
    [HasPermission(Permissions.SuppliersManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await parties.DeleteAsync(Type, id, ct);
        return NoContent();
    }

    /// <summary>Account statement with running balance. Dates are yyyy-MM-dd; both optional.</summary>
    [HttpGet("{id:guid}/statement")]
    [HasPermission(Permissions.SuppliersView)]
    public async Task<ActionResult<StatementDto>> Statement(Guid id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        Ok(await parties.GetStatementAsync(Type, id, from, to, ct));

    /// <summary>Positive amount: you owe more. Negative: you owe less (e.g. discount received).</summary>
    [HttpPost("{id:guid}/adjustments")]
    [HasPermission(Permissions.SuppliersPayments)]
    public async Task<ActionResult<PartyDto>> Adjust(Guid id, BalanceAdjustmentRequest request, CancellationToken ct) =>
        Ok(await parties.AdjustBalanceAsync(Type, id, request, ct));

    /// <summary>All payments made to suppliers.</summary>
    [HttpGet("payments")]
    [HasPermission(Permissions.SuppliersView)]
    public async Task<ActionResult<PagedResult<PaymentDto>>> AllPayments([FromQuery] PaymentQuery query, CancellationToken ct) =>
        Ok(await payments.ListAsync(Type, query, ct));

    [HttpGet("{id:guid}/payments")]
    [HasPermission(Permissions.SuppliersView)]
    public async Task<ActionResult<PagedResult<PaymentDto>>> Payments(Guid id, [FromQuery] PaymentQuery query, CancellationToken ct)
    {
        query.PartyId = id;
        return Ok(await payments.ListAsync(Type, query, ct));
    }

    /// <summary>Record money paid to this supplier. Gets the next PAY- number.</summary>
    [HttpPost("{id:guid}/payments")]
    [HasPermission(Permissions.SuppliersPayments)]
    public async Task<ActionResult<PaymentDto>> RecordPayment(Guid id, RecordPaymentRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await payments.RecordAsync(Type, id, request, ct));

    [HttpPost("{id:guid}/payments/{paymentId:guid}/void")]
    [HasPermission(Permissions.SuppliersPayments)]
    public async Task<ActionResult<PaymentDto>> VoidPayment(Guid id, Guid paymentId, VoidPaymentRequest request, CancellationToken ct) =>
        Ok(await payments.VoidAsync(Type, id, paymentId, request, ct));
}

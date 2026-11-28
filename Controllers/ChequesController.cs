using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Cheques;
using ClearwaterERP.Api.Services.Subscriptions;
using Microsoft.AspNetCore.Mvc;

namespace ClearwaterERP.Api.Controllers;

/// <summary>
/// Cheque register: cheques received from customers and issued to suppliers, including post-dated ones. Pro plan.
/// A cheque changes the party's balance only when it is cleared (that records an RCPT-/PAY- payment).
/// </summary>
[ApiController]
[Route("api/cheques")]
[Tags("Cheques")]
[RequiresFeature(PlanFeature.Cheques)]
public class ChequesController(ChequeService cheques) : ControllerBase
{
    /// <summary>Oldest cheque date first. Filter by direction, status, party, cheque date range or search text.</summary>
    [HttpGet]
    [HasPermission(Permissions.ChequesView)]
    public async Task<ActionResult<PagedResult<ChequeDto>>> List([FromQuery] ChequeQuery query, CancellationToken ct) =>
        Ok(await cheques.ListAsync(query, ct));

    /// <summary>Open totals per direction, pending cheques whose date has passed, and those due in the next dueWithinDays (default 7).</summary>
    [HttpGet("summary")]
    [HasPermission(Permissions.ChequesView)]
    public async Task<ActionResult<ChequeSummaryDto>> Summary([FromQuery] int dueWithinDays = 7, CancellationToken ct = default) =>
        Ok(await cheques.SummaryAsync(dueWithinDays, ct));

    /// <summary>Includes the full history (received, deposited, bounced, deposited again...).</summary>
    [HttpGet("{id:guid}")]
    [HasPermission(Permissions.ChequesView)]
    public async Task<ActionResult<ChequeDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await cheques.GetAsync(id, ct));

    /// <summary>Received: partyId is a customer, gets CHR-. Issued: partyId is a supplier, gets CHI-. Does not change the balance yet.</summary>
    [HttpPost]
    [HasPermission(Permissions.ChequesManage)]
    public async Task<ActionResult<ChequeDto>> Create(CreateChequeRequest request, CancellationToken ct)
    {
        var cheque = await cheques.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = cheque.Id }, cheque);
    }

    /// <summary>Pending cheques only.</summary>
    [HttpPut("{id:guid}")]
    [HasPermission(Permissions.ChequesManage)]
    public async Task<ActionResult<ChequeDto>> Update(Guid id, UpdateChequeRequest request, CancellationToken ct) =>
        Ok(await cheques.UpdateAsync(id, request, ct));

    /// <summary>Received cheques: Pending or Bounced → Deposited. Not before the cheque date.</summary>
    [HttpPost("{id:guid}/deposit")]
    [HasPermission(Permissions.ChequesManage)]
    public async Task<ActionResult<ChequeDto>> Deposit(Guid id, DepositChequeRequest request, CancellationToken ct) =>
        Ok(await cheques.DepositAsync(id, request, ct));

    /// <summary>→ Cleared. Records the payment dated the clearing date, reducing what the party owes / is owed.</summary>
    [HttpPost("{id:guid}/clear")]
    [HasPermission(Permissions.ChequesManage)]
    public async Task<ActionResult<ChequeDto>> Clear(Guid id, ClearChequeRequest request, CancellationToken ct) =>
        Ok(await cheques.ClearAsync(id, request, ct));

    /// <summary>→ Bounced. If it had cleared, the payment is voided and the balance goes back. Received cheques can then be deposited again.</summary>
    [HttpPost("{id:guid}/bounce")]
    [HasPermission(Permissions.ChequesManage)]
    public async Task<ActionResult<ChequeDto>> Bounce(Guid id, BounceChequeRequest request, CancellationToken ct) =>
        Ok(await cheques.BounceAsync(id, request, ct));

    /// <summary>Pending or Bounced → Cancelled (returned, torn up, stopped). Final.</summary>
    [HttpPost("{id:guid}/cancel")]
    [HasPermission(Permissions.ChequesManage)]
    public async Task<ActionResult<ChequeDto>> Cancel(Guid id, CancelChequeRequest request, CancellationToken ct) =>
        Ok(await cheques.CancelAsync(id, request, ct));
}

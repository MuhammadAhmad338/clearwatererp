namespace ClearwaterERP.Api.Entities;

public enum ChequeDirection
{
    /// <summary>A customer's cheque handed to us.</summary>
    Received,
    /// <summary>Our cheque handed to a supplier.</summary>
    Issued,
}

public enum ChequeStatus
{
    /// <summary>Received: in hand, not yet banked. Issued: handed over, not yet presented.</summary>
    Pending,
    /// <summary>Received cheques only: handed to our bank, waiting for clearing.</summary>
    Deposited,
    /// <summary>Money moved. A payment (RCPT- / PAY-) was recorded and the party's balance changed.</summary>
    Cleared,
    /// <summary>Dishonoured. A received cheque can be deposited again.</summary>
    Bounced,
    /// <summary>Returned to the party, torn up or stopped. Final.</summary>
    Cancelled,
}

/// <summary>
/// A cheque received from a customer or issued to a supplier, often post-dated.
/// It does not touch the party's balance until it clears: clearing records a Payment
/// (method Cheque) and that payment moves the ledger. A cleared cheque that bounces later
/// voids its payment, so the balance goes back.
/// </summary>
public class Cheque : TenantEntity
{
    /// <summary>Our register number: CHR-00001 (received) / CHI-00001 (issued).</summary>
    public required string Number { get; set; }

    public ChequeDirection Direction { get; set; }

    /// <summary>The customer (received) or supplier (issued).</summary>
    public Guid PartyId { get; set; }
    public Party Party { get; set; } = null!;

    /// <summary>The number printed on the cheque leaf.</summary>
    public required string ChequeNumber { get; set; }
    /// <summary>Bank the cheque is drawn on: the customer's bank (received) or ours (issued).</summary>
    public required string BankName { get; set; }
    public string? BranchName { get; set; }

    /// <summary>The date written on the cheque. Later than IssueDate for a post-dated cheque. It can't be banked before this.</summary>
    public DateOnly ChequeDate { get; set; }
    /// <summary>The day it was received from the customer / handed to the supplier.</summary>
    public DateOnly IssueDate { get; set; }
    public decimal Amount { get; set; }

    public ChequeStatus Status { get; set; } = ChequeStatus.Pending;

    /// <summary>Received cheques: where we deposited it, e.g. "Meezan Bank - Current A/C". Free text until bank accounts exist.</summary>
    public string? DepositAccount { get; set; }
    public DateOnly? DepositedOn { get; set; }
    public DateOnly? ClearedOn { get; set; }
    public DateOnly? BouncedOn { get; set; }
    public string? BounceReason { get; set; }
    public int BounceCount { get; set; }
    public DateOnly? CancelledOn { get; set; }
    public string? CancelReason { get; set; }

    /// <summary>Set while cleared; points at the payment that moved the ledger.</summary>
    public Guid? PaymentId { get; set; }
    public Payment? Payment { get; set; }

    public string? Note { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public List<ChequeEvent> Events { get; set; } = [];
}

/// <summary>One step in a cheque's life (received, deposited, bounced, deposited again...). Never edited.</summary>
public class ChequeEvent : TenantEntity
{
    public Guid ChequeId { get; set; }
    public Cheque Cheque { get; set; } = null!;

    /// <summary>The status the cheque moved to.</summary>
    public ChequeStatus Status { get; set; }
    public DateOnly EventDate { get; set; }
    public string? Note { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

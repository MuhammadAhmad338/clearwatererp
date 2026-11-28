using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.DTOs;

public record ChequeEventDto(ChequeStatus Status, DateOnly EventDate, string? Note, string? CreatedBy, DateTime CreatedAt);

/// <summary>
/// DaysToChequeDate: 0 = can be banked today, positive = post-dated (days to go), negative = date passed that many days ago.
/// PaymentNumber is the RCPT-/PAY- created when it cleared.
/// </summary>
public record ChequeDto(
    Guid Id,
    string Number,
    ChequeDirection Direction,
    Guid PartyId,
    string PartyCode,
    string PartyName,
    string ChequeNumber,
    string BankName,
    string? BranchName,
    DateOnly ChequeDate,
    DateOnly IssueDate,
    decimal Amount,
    ChequeStatus Status,
    int DaysToChequeDate,
    string? DepositAccount,
    DateOnly? DepositedOn,
    DateOnly? ClearedOn,
    DateOnly? BouncedOn,
    string? BounceReason,
    int BounceCount,
    DateOnly? CancelledOn,
    string? CancelReason,
    Guid? PaymentId,
    string? PaymentNumber,
    string? Note,
    string? CreatedBy,
    DateTime CreatedAt,
    IReadOnlyList<ChequeEventDto> Events);

public record ChequeSummaryRowDto(
    Guid Id,
    string Number,
    ChequeDirection Direction,
    Guid PartyId,
    string PartyName,
    string ChequeNumber,
    string BankName,
    DateOnly ChequeDate,
    decimal Amount,
    ChequeStatus Status,
    int DaysToChequeDate);

/// <summary>
/// Direction + party: Received needs a customer id, Issued a supplier id.
/// IssueDate defaults to today. ChequeDate can be in the future (post-dated).
/// </summary>
public record CreateChequeRequest(
    ChequeDirection Direction,
    Guid PartyId,
    string ChequeNumber,
    string BankName,
    string? BranchName,
    DateOnly ChequeDate,
    DateOnly? IssueDate,
    decimal Amount,
    string? Note);

/// <summary>Pending cheques only. Direction can't change.</summary>
public record UpdateChequeRequest(
    Guid PartyId,
    string ChequeNumber,
    string BankName,
    string? BranchName,
    DateOnly ChequeDate,
    DateOnly IssueDate,
    decimal Amount,
    string? Note);

/// <summary>Date defaults to today and can't be before the cheque date.</summary>
public record DepositChequeRequest(DateOnly? Date, string? DepositAccount, string? Note);

/// <summary>Date defaults to today and can't be before the cheque date. It becomes the payment date.</summary>
public record ClearChequeRequest(DateOnly? Date, string? Note);

/// <summary>Reason as written on the bank's return memo, e.g. "Insufficient funds".</summary>
public record BounceChequeRequest(DateOnly? Date, string Reason);

public record CancelChequeRequest(DateOnly? Date, string Reason);

public class ChequeQuery : PagedQuery
{
    public ChequeDirection? Direction { get; set; }
    public ChequeStatus? Status { get; set; }
    public Guid? PartyId { get; set; }
    /// <summary>Cheque date range (yyyy-MM-dd).</summary>
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    /// <summary>Matches register number, cheque number, bank or party name.</summary>
    public string? Search { get; set; }
}

/// <summary>Amount and count of open cheques (Pending, Deposited, Bounced) in one group.</summary>
public record ChequeTotalsDto(int Count, decimal Amount);

/// <summary>
/// Open cheques for one direction. Overdue: cheque date passed but still pending (not banked / not presented).
/// DueSoon: pending with a cheque date in the next N days (including today).
/// </summary>
public record ChequeDirectionSummaryDto(
    ChequeTotalsDto Pending,
    ChequeTotalsDto Deposited,
    ChequeTotalsDto Bounced,
    IReadOnlyList<ChequeSummaryRowDto> Overdue,
    IReadOnlyList<ChequeSummaryRowDto> DueSoon);

public record ChequeSummaryDto(DateOnly Today, int DueWithinDays, ChequeDirectionSummaryDto Received, ChequeDirectionSummaryDto Issued);

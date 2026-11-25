using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.DTOs;

/// <summary>
/// Balance is what is owed. For a customer, positive means they owe you (receivable).
/// For a supplier, positive means you owe them (payable). Negative means an advance or credit.
/// </summary>
public record PartyDto(
    Guid Id,
    PartyType Type,
    string Code,
    string Name,
    string? ContactPerson,
    string? Phone,
    string? Email,
    string? Address,
    string? TaxNumber,
    decimal? CreditLimit,
    int PaymentTermsDays,
    string? Notes,
    bool IsActive,
    decimal Balance,
    DateTime CreatedAt);

/// <summary>Contact fields shared by create and update, validated by one set of rules.</summary>
public interface IPartyDetails
{
    string Name { get; }
    string? ContactPerson { get; }
    string? Phone { get; }
    string? Email { get; }
    string? Address { get; }
    string? TaxNumber { get; }
    decimal? CreditLimit { get; }
    int PaymentTermsDays { get; }
    string? Notes { get; }
}

/// <summary>
/// Code is optional: leave it empty to get the next C-00001 / S-00001.
/// OpeningBalance is what is owed on the day you start using ClearwaterERP (positive = owed, negative = advance).
/// </summary>
public record CreatePartyRequest(
    string? Code,
    string Name,
    string? ContactPerson,
    string? Phone,
    string? Email,
    string? Address,
    string? TaxNumber,
    decimal? CreditLimit,
    int PaymentTermsDays,
    string? Notes,
    decimal OpeningBalance = 0,
    DateOnly? OpeningBalanceDate = null) : IPartyDetails;

public record UpdatePartyRequest(
    string Code,
    string Name,
    string? ContactPerson,
    string? Phone,
    string? Email,
    string? Address,
    string? TaxNumber,
    decimal? CreditLimit,
    int PaymentTermsDays,
    string? Notes,
    bool IsActive = true) : IPartyDetails;

public class PartyQuery : PagedQuery
{
    /// <summary>Matches name, code, phone, email or contact person.</summary>
    public string? Search { get; set; }
    /// <summary>Leave empty for active only; false for inactive only.</summary>
    public bool? IsActive { get; set; }
    /// <summary>Only those with a non-zero balance.</summary>
    public bool WithBalanceOnly { get; set; }
}

/// <summary>Positive Amount increases what is owed, negative decreases it. Reason is required for the audit trail.</summary>
public record BalanceAdjustmentRequest(decimal Amount, DateOnly? EntryDate, string Reason);

public record LedgerEntryDto(
    Guid Id,
    DateOnly EntryDate,
    LedgerEntryType Type,
    string? ReferenceNumber,
    string? Description,
    decimal Debit,
    decimal Credit,
    decimal Balance); // running balance after this entry, same sign meaning as PartyDto.Balance

public record StatementDto(
    Guid PartyId,
    PartyType Type,
    string Code,
    string Name,
    DateOnly? From,
    DateOnly? To,
    decimal OpeningBalance,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal ClosingBalance,
    IReadOnlyList<LedgerEntryDto> Entries);

// ---------- Payments ----------

public record PaymentDto(
    Guid Id,
    string Number,
    Guid PartyId,
    string PartyCode,
    string PartyName,
    DateOnly PaymentDate,
    decimal Amount,
    PaymentMethod Method,
    string? Reference,
    string? Note,
    bool IsVoided,
    DateTime? VoidedAt,
    string? VoidReason,
    string? CreatedBy,
    DateTime CreatedAt);

/// <summary>PaymentDate defaults to today.</summary>
public record RecordPaymentRequest(decimal Amount, PaymentMethod Method, DateOnly? PaymentDate, string? Reference, string? Note);

public record VoidPaymentRequest(string Reason);

public class PaymentQuery : PagedQuery
{
    public Guid? PartyId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public PaymentMethod? Method { get; set; }
    public bool IncludeVoided { get; set; }
}

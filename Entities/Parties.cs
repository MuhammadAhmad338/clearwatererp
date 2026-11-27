namespace ClearwaterERP.Api.Entities;

public enum PartyType
{
    Customer,
    Supplier
}

/// <summary>
/// A customer or a supplier. Both share one table, so the ledger has a real foreign key;
/// the API exposes them separately as /api/customers and /api/suppliers.
/// </summary>
public class Party : TenantEntity
{
    public PartyType Type { get; set; }

    /// <summary>Unique per company and type. Generated (C-00001 / S-00001) when not given.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }

    /// <summary>VAT / GST / NTN or similar registration number.</summary>
    public string? TaxNumber { get; set; }

    /// <summary>Customers only. Maximum amount they may owe; null = no limit. Enforced by sales invoicing.</summary>
    public decimal? CreditLimit { get; set; }

    /// <summary>Days until an invoice/bill is due, e.g. 30 for "Net 30". 0 = due immediately.</summary>
    public int PaymentTermsDays { get; set; }

    public string? Notes { get; set; }
    public bool IsActive { get; set; } = true;
}

public enum LedgerEntryType
{
    OpeningBalance,
    Payment,
    PaymentVoid,
    Adjustment,
    PurchaseBill,
    PurchaseBillVoid,
    PurchaseReturn,
    SalesInvoice,
    SalesInvoiceVoid,
    /// <summary>Income tax the customer deducts at source on an invoice; reduces what they owe.</summary>
    WithholdingTax,
    WithholdingTaxVoid,
    SalesReturn,
}

/// <summary>
/// One line in a customer's or supplier's account, never edited or deleted (corrections are new entries).
/// Debit/Credit are from the company's books:
///   Customer: Debit = they owe us more (invoice), Credit = they owe less (payment received).
///   Supplier: Credit = we owe them more (bill),   Debit = we owe less (payment made).
/// Only PartyLedgerService creates these.
/// </summary>
public class PartyLedgerEntry : TenantEntity
{
    public Guid PartyId { get; set; }
    public Party Party { get; set; } = null!;

    /// <summary>The business date the entry counts on (can be back-dated), separate from CreatedAt.</summary>
    public DateOnly EntryDate { get; set; }

    public LedgerEntryType Type { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }

    /// <summary>What caused it, e.g. "Payment", later "SalesInvoice". ReferenceNumber is the human-readable number.</summary>
    public required string ReferenceType { get; set; }
    public Guid ReferenceId { get; set; }
    public string? ReferenceNumber { get; set; }

    public string? Description { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

public enum PaymentMethod
{
    Cash,
    BankTransfer,
    Card,
    Cheque,
    MobileWallet,
    Other
}

/// <summary>Money received from a customer or paid to a supplier. Voided, never deleted.</summary>
public class Payment : TenantEntity
{
    /// <summary>RCPT-00001 for customer receipts, PAY-00001 for supplier payments.</summary>
    public required string Number { get; set; }

    public Guid PartyId { get; set; }
    public Party Party { get; set; } = null!;

    public DateOnly PaymentDate { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }

    /// <summary>Cheque number, bank transaction id, etc.</summary>
    public string? Reference { get; set; }
    public string? Note { get; set; }

    public bool IsVoided { get; set; }
    public DateTime? VoidedAt { get; set; }
    public string? VoidReason { get; set; }

    public Guid? CreatedByUserId { get; set; }
}

/// <summary>Per-company counters behind document numbers. Only NumberingService touches it.</summary>
public class DocumentSequence : TenantEntity
{
    public required string Name { get; set; }
    public long LastValue { get; set; }
}

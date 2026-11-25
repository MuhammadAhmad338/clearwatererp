using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;

namespace ClearwaterERP.Api.Services.Parties;

/// <summary>
/// THE ONLY PLACE PARTY LEDGER ENTRIES ARE CREATED. Payments and adjustments use it today;
/// sales invoices, purchase bills and returns will call <see cref="Post"/> too.
///
/// Callers think in "what is owed" terms (+ owed more, - owed less) and this class turns that
/// into the right debit/credit for a customer or a supplier.
/// </summary>
public sealed class PartyLedgerService(AppDbContext db, ICurrentUser currentUser)
{
    /// <summary>
    /// Adds a ledger entry to the context. The CALLER saves, so the entry commits together with
    /// the document that caused it (payment, invoice...).
    /// </summary>
    /// <param name="owedChange">+ increases what is owed (customer owes us / we owe supplier), - decreases it.</param>
    public PartyLedgerEntry Post(
        Party party,
        LedgerEntryType type,
        decimal owedChange,
        DateOnly entryDate,
        string referenceType,
        Guid referenceId,
        string? referenceNumber,
        string? description)
    {
        if (owedChange == 0)
            throw new BusinessRuleException("A ledger entry needs a non-zero amount.");

        // Customer owing more = debit. Supplier owing more (we owe them) = credit.
        var isDebit = (party.Type == PartyType.Customer) == (owedChange > 0);
        var amount = Math.Abs(owedChange);

        var entry = new PartyLedgerEntry
        {
            PartyId = party.Id,
            EntryDate = entryDate,
            Type = type,
            Debit = isDebit ? amount : 0,
            Credit = isDebit ? 0 : amount,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ReferenceNumber = referenceNumber,
            Description = description,
            CreatedByUserId = currentUser.UserId,
        };
        db.PartyLedgerEntries.Add(entry);
        return entry;
    }

    /// <summary>What is owed, given a debit/credit pair. Positive = receivable (customer) or payable (supplier).</summary>
    public static decimal Owed(PartyType type, decimal debit, decimal credit) =>
        type == PartyType.Customer ? debit - credit : credit - debit;

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
}

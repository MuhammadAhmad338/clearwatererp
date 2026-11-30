using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Parties;

/// <summary>
/// Customers and suppliers: the same code serves both, and every method takes the PartyType.
/// A supplier's id used on a customer route counts as "not found", and the reverse.
/// </summary>
public sealed class PartyService(AppDbContext db, PartyLedgerService ledger, NumberingService numbering)
{
    public const string OpeningBalanceReference = "OpeningBalance";
    public const string AdjustmentReference = "Adjustment";

    private sealed class PartyRow
    {
        public required Party Party { get; init; }
        public decimal Balance { get; init; }
    }

    private IQueryable<PartyRow> Rows(PartyType type) =>
        db.Parties.AsNoTracking()
            .Where(p => p.Type == type)
            .Select(p => new PartyRow
            {
                Party = p,
                Balance = db.PartyLedgerEntries
                    .Where(e => e.PartyId == p.Id)
                    .Sum(e => type == PartyType.Customer ? e.Debit - e.Credit : e.Credit - e.Debit),
            });

    public async Task<PagedResult<PartyDto>> ListAsync(PartyType type, PartyQuery query, CancellationToken ct)
    {
        var rows = Rows(type).Where(r => r.Party.IsActive == (query.IsActive ?? true));

        if (query.WithBalanceOnly) rows = rows.Where(r => r.Balance != 0);
        if (Search.Pattern(query.Search) is { } pattern)
        {
            rows = rows.Where(r =>
                EF.Functions.ILike(r.Party.Name, pattern, Search.Escape) ||
                EF.Functions.ILike(r.Party.Code, pattern, Search.Escape) ||
                EF.Functions.ILike(r.Party.Phone!, pattern, Search.Escape) ||
                EF.Functions.ILike(r.Party.Email!, pattern, Search.Escape) ||
                EF.Functions.ILike(r.Party.ContactPerson!, pattern, Search.Escape));
        }

        var total = await rows.CountAsync(ct);
        var page = await rows
            .OrderBy(r => r.Party.Name)
            .Skip(query.Skip).Take(query.PageSize)
            .ToListAsync(ct);

        return new PagedResult<PartyDto>(page.Select(ToDto).ToList(), query.Page, query.PageSize, total);
    }

    public async Task<PartyDto> GetAsync(PartyType type, Guid id, CancellationToken ct) =>
        ToDto(await Rows(type).FirstOrDefaultAsync(r => r.Party.Id == id, ct)
              ?? throw new NotFoundException($"{type} not found."));

    public async Task<PartyDto> CreateAsync(PartyType type, CreatePartyRequest request, CancellationToken ct)
    {
        var party = await db.InTransactionAsync(async () =>
        {
            var code = string.IsNullOrWhiteSpace(request.Code)
                ? await NextFreeCodeAsync(type, ct)
                : request.Code.Trim().ToUpperInvariant();
            await EnsureCodeFreeAsync(type, code, null, ct);

            var party = new Party { Type = type, Code = code, Name = "" };
            ApplyDetails(party, request);
            db.Parties.Add(party);

            if (request.OpeningBalance != 0)
            {
                ledger.Post(party, LedgerEntryType.OpeningBalance, request.OpeningBalance,
                    request.OpeningBalanceDate ?? PartyLedgerService.Today,
                    OpeningBalanceReference, party.Id, null, "Opening balance");
            }

            await SaveAsync(type, ct);
            return party;
        }, ct);

        return await GetAsync(type, party.Id, ct);
    }

    public async Task<PartyDto> UpdateAsync(PartyType type, Guid id, UpdatePartyRequest request, CancellationToken ct)
    {
        var party = await FindAsync(type, id, ct);
        var code = request.Code.Trim().ToUpperInvariant();
        await EnsureCodeFreeAsync(type, code, id, ct);

        party.Code = code;
        ApplyDetails(party, request);
        party.IsActive = request.IsActive;
        await SaveAsync(type, ct);

        return await GetAsync(type, id, ct);
    }

    /// <summary>Only for records created by mistake. Anyone with ledger history must be deactivated instead.</summary>
    public async Task DeleteAsync(PartyType type, Guid id, CancellationToken ct)
    {
        var party = await FindAsync(type, id, ct);
        if (await db.PartyLedgerEntries.AnyAsync(e => e.PartyId == id, ct))
            throw new BusinessRuleException($"This {type.ToString().ToLower()} has account history. Deactivate them instead (set isActive to false).");

        db.Parties.Remove(party);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Corrects a balance: write-offs, discounts given after the fact, fixing a mistaken opening balance...</summary>
    public async Task<PartyDto> AdjustBalanceAsync(PartyType type, Guid id, BalanceAdjustmentRequest request, CancellationToken ct)
    {
        var party = await FindAsync(type, id, ct);
        ledger.Post(party, LedgerEntryType.Adjustment, request.Amount,
            request.EntryDate ?? PartyLedgerService.Today,
            AdjustmentReference, Guid.CreateVersion7(), null, request.Reason.Trim());
        await db.SaveChangesAsync(ct);
        return await GetAsync(type, id, ct);
    }

    /// <summary>The account statement: opening balance at From, every entry in the range with a running balance, closing balance.</summary>
    public async Task<StatementDto> GetStatementAsync(PartyType type, Guid id, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (from is not null && to is not null && from > to)
            throw new BusinessRuleException("'from' must be on or before 'to'.");

        var party = await FindAsync(type, id, ct);
        var entries = db.PartyLedgerEntries.AsNoTracking().Where(e => e.PartyId == id);

        var opening = 0m;
        if (from is { } start)
        {
            var before = entries.Where(e => e.EntryDate < start);
            opening = PartyLedgerService.Owed(type, await before.SumAsync(e => e.Debit, ct), await before.SumAsync(e => e.Credit, ct));
        }

        // Entries saved together (an invoice and its withholding tax) share CreatedAt, and v7 ids aren't
        // ordered within one millisecond, so put the entry that raises the balance first. Otherwise the
        // running balance could dip for a line before the invoice it belongs to.
        var inRange = await entries
            .Where(e => (from == null || e.EntryDate >= from) && (to == null || e.EntryDate <= to))
            .OrderBy(e => e.EntryDate).ThenBy(e => e.CreatedAt)
            .ThenByDescending(e => type == PartyType.Customer ? e.Debit : e.Credit)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);

        var running = opening;
        var lines = inRange.Select(e =>
        {
            running += PartyLedgerService.Owed(type, e.Debit, e.Credit);
            return new LedgerEntryDto(e.Id, e.EntryDate, e.Type, e.ReferenceNumber, e.Description, e.Debit, e.Credit, running);
        }).ToList();

        return new StatementDto(
            party.Id, type, party.Code, party.Name, from, to,
            opening,
            inRange.Sum(e => e.Debit),
            inRange.Sum(e => e.Credit),
            running,
            lines);
    }

    internal async Task<Party> FindAsync(PartyType type, Guid id, CancellationToken ct) =>
        await db.Parties.FirstOrDefaultAsync(p => p.Id == id && p.Type == type, ct)
        ?? throw new NotFoundException($"{type} not found.");

    private static void ApplyDetails(Party party, IPartyDetails details)
    {
        party.Name = details.Name.Trim();
        party.ContactPerson = Clean(details.ContactPerson);
        party.Phone = Clean(details.Phone);
        party.Email = Clean(details.Email)?.ToLowerInvariant();
        party.Address = Clean(details.Address);
        party.TaxNumber = Clean(details.TaxNumber);
        party.CreditLimit = party.Type == PartyType.Customer ? details.CreditLimit : null;
        party.PaymentTermsDays = details.PaymentTermsDays;
        party.Notes = Clean(details.Notes);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Next generated code, skipping any that someone already typed in by hand.</summary>
    private async Task<string> NextFreeCodeAsync(PartyType type, CancellationToken ct)
    {
        var series = type == PartyType.Customer ? DocumentSeries.CustomerCode : DocumentSeries.SupplierCode;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var code = await numbering.NextAsync(series, ct);
            if (!await db.Parties.AnyAsync(p => p.Type == type && p.Code == code, ct))
                return code;
        }
        throw new ConflictException("Couldn't generate a free code. Please enter one.");
    }

    private async Task EnsureCodeFreeAsync(PartyType type, string code, Guid? exceptId, CancellationToken ct)
    {
        if (await db.Parties.AnyAsync(p => p.Type == type && p.Code == code && p.Id != exceptId, ct))
            throw new ConflictException($"{type} code '{code}' is already in use.");
    }

    private async Task SaveAsync(PartyType type, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            throw new ConflictException($"That {type.ToString().ToLower()} code is already in use.");
        }
    }

    private static PartyDto ToDto(PartyRow row)
    {
        var p = row.Party;
        return new PartyDto(p.Id, p.Type, p.Code, p.Name, p.ContactPerson, p.Phone, p.Email, p.Address,
            p.TaxNumber, p.CreditLimit, p.PaymentTermsDays, p.Notes, p.IsActive, row.Balance, p.CreatedAt);
    }
}

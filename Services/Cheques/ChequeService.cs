using System.Linq.Expressions;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Parties;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Cheques;

/// <summary>
/// The cheque register: cheques received from customers and issued to suppliers, including post-dated ones.
///
///   Received: Pending → Deposited → Cleared        Issued: Pending → Cleared
///                 ↘ Cleared (cashed at counter)            Pending → Bounced → Cancelled
///             Deposited/Cleared → Bounced → Deposited again / Cancelled
///             Pending → Cancelled (returned to customer)
///
/// Only clearing touches the party's balance: it records a Payment (method Cheque) through PaymentService.
/// A cleared cheque that bounces voids that payment, dated the bounce date.
/// </summary>
public sealed class ChequeService(
    AppDbContext db,
    PartyService parties,
    PaymentService payments,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    private const string ChequesTable = "cheques";
    private const int MaxSummaryRows = 100;

    private static DateOnly Today => PartyLedgerService.Today;

    // ---------- Register ----------

    public async Task<ChequeDto> CreateAsync(CreateChequeRequest request, CancellationToken ct)
    {
        var party = await parties.FindAsync(PartyTypeFor(request.Direction), request.PartyId, ct);
        var issueDate = request.IssueDate ?? Today;
        var chequeNumber = request.ChequeNumber.Trim();
        var bankName = request.BankName.Trim();
        await EnsureNotDuplicateAsync(request.Direction, party.Id, bankName, chequeNumber, null, ct);

        var cheque = await db.InTransactionAsync(async () =>
        {
            var cheque = new Cheque
            {
                Number = await numbering.NextAsync(
                    request.Direction == ChequeDirection.Received ? DocumentSeries.ChequeReceived : DocumentSeries.ChequeIssued, ct),
                Direction = request.Direction,
                PartyId = party.Id,
                ChequeNumber = chequeNumber,
                BankName = bankName,
                BranchName = Clean(request.BranchName),
                ChequeDate = request.ChequeDate,
                IssueDate = issueDate,
                Amount = request.Amount,
                Note = Clean(request.Note),
                CreatedByUserId = currentUser.UserId,
            };
            db.Cheques.Add(cheque);
            AddEvent(cheque, ChequeStatus.Pending, issueDate,
                request.Direction == ChequeDirection.Received ? "Received" : "Issued");

            await db.SaveChangesAsync(ct);
            return cheque;
        }, ct);

        return await GetAsync(cheque.Id, ct);
    }

    /// <summary>Fix typos while the cheque is still pending (nothing has happened to it yet).</summary>
    public async Task<ChequeDto> UpdateAsync(Guid id, UpdateChequeRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var cheque = await LockAndLoadAsync(id, ct);
            if (cheque.Status != ChequeStatus.Pending)
                throw new BusinessRuleException($"Cheque {cheque.Number} is {cheque.Status}; only pending cheques can be edited.");

            var party = await parties.FindAsync(PartyTypeFor(cheque.Direction), request.PartyId, ct);
            var chequeNumber = request.ChequeNumber.Trim();
            var bankName = request.BankName.Trim();
            await EnsureNotDuplicateAsync(cheque.Direction, party.Id, bankName, chequeNumber, cheque.Id, ct);

            cheque.PartyId = party.Id;
            cheque.ChequeNumber = chequeNumber;
            cheque.BankName = bankName;
            cheque.BranchName = Clean(request.BranchName);
            cheque.ChequeDate = request.ChequeDate;
            cheque.IssueDate = request.IssueDate;
            cheque.Amount = request.Amount;
            cheque.Note = Clean(request.Note);

            await db.SaveChangesAsync(ct);
            return cheque;
        }, ct);

        return await GetAsync(id, ct);
    }

    // ---------- Lifecycle ----------

    /// <summary>Received cheques: handed to our bank. Also used to re-present a bounced cheque.</summary>
    public Task<ChequeDto> DepositAsync(Guid id, DepositChequeRequest request, CancellationToken ct) =>
        TransitionAsync(id, ct, cheque =>
        {
            if (cheque.Direction != ChequeDirection.Received)
                throw new BusinessRuleException("Only received cheques are deposited. Mark an issued cheque as cleared when your bank pays it.");
            EnsureStatus(cheque, "deposited", ChequeStatus.Pending, ChequeStatus.Bounced);

            var date = request.Date ?? Today;
            EnsureNotBeforeChequeDate(cheque, date, "deposited");
            EnsureNotBefore(date, cheque.BouncedOn, "the bounce date");

            var again = cheque.Status == ChequeStatus.Bounced;
            cheque.Status = ChequeStatus.Deposited;
            cheque.DepositedOn = date;
            cheque.DepositAccount = Clean(request.DepositAccount) ?? cheque.DepositAccount;
            AddEvent(cheque, ChequeStatus.Deposited, date, Join(
                again ? "Deposited again" : "Deposited",
                cheque.DepositAccount is null ? null : $"to {cheque.DepositAccount}",
                Clean(request.Note)));
            return Task.CompletedTask;
        });

    /// <summary>Money moved: records the RCPT-/PAY- payment (dated the clearing date), which reduces the balance.</summary>
    public Task<ChequeDto> ClearAsync(Guid id, ClearChequeRequest request, CancellationToken ct) =>
        TransitionAsync(id, ct, async cheque =>
        {
            if (cheque.Direction == ChequeDirection.Received)
                EnsureStatus(cheque, "cleared", ChequeStatus.Pending, ChequeStatus.Deposited);
            else
                EnsureStatus(cheque, "cleared", ChequeStatus.Pending);

            var date = request.Date ?? Today;
            EnsureNotBeforeChequeDate(cheque, date, "cleared");
            if (cheque.Status == ChequeStatus.Deposited)
                EnsureNotBefore(date, cheque.DepositedOn, "the deposit date");

            var party = await parties.FindAsync(PartyTypeFor(cheque.Direction), cheque.PartyId, ct);
            var payment = await payments.AddAsync(party, cheque.Amount, PaymentMethod.Cheque, date,
                Truncate($"Chq {cheque.ChequeNumber}, {cheque.BankName}", 100),
                Truncate(Join($"Cheque {cheque.Number}", Clean(request.Note))!, 500), ct);

            cheque.Status = ChequeStatus.Cleared;
            cheque.ClearedOn = date;
            cheque.Payment = payment;
            AddEvent(cheque, ChequeStatus.Cleared, date, Join($"Cleared, payment {payment.Number}", Clean(request.Note)));
        });

    /// <summary>Dishonoured by the bank. If it had already cleared, its payment is voided and the balance goes back.</summary>
    public Task<ChequeDto> BounceAsync(Guid id, BounceChequeRequest request, CancellationToken ct) =>
        TransitionAsync(id, ct, async cheque =>
        {
            if (cheque.Direction == ChequeDirection.Received)
                EnsureStatus(cheque, "marked as bounced", ChequeStatus.Deposited, ChequeStatus.Cleared);
            else
                EnsureStatus(cheque, "marked as bounced", ChequeStatus.Pending, ChequeStatus.Cleared);

            var date = request.Date ?? Today;
            var reason = request.Reason.Trim();
            EnsureNotBeforeChequeDate(cheque, date, "bounced");
            EnsureNotBefore(date, cheque.Status == ChequeStatus.Cleared ? cheque.ClearedOn : cheque.DepositedOn,
                cheque.Status == ChequeStatus.Cleared ? "the clearing date" : "the deposit date");

            string? voidedPayment = null;
            if (cheque.Status == ChequeStatus.Cleared && cheque.PaymentId is { } paymentId)
            {
                var party = await parties.FindAsync(PartyTypeFor(cheque.Direction), cheque.PartyId, ct);
                var payment = await db.Payments.FirstAsync(p => p.Id == paymentId, ct);
                payments.Void(party, payment, Truncate($"Cheque {cheque.Number} bounced: {reason}", 500), date);
                voidedPayment = payment.Number;
                cheque.PaymentId = null;
                cheque.Payment = null;
                cheque.ClearedOn = null;
            }

            cheque.Status = ChequeStatus.Bounced;
            cheque.BouncedOn = date;
            cheque.BounceReason = reason;
            cheque.BounceCount++;
            AddEvent(cheque, ChequeStatus.Bounced, date,
                Truncate(Join($"Bounced: {reason}", voidedPayment is null ? null : $"payment {voidedPayment} voided")!, 500));
        });

    /// <summary>Returned to the party, torn up or stopped before it was paid. Final.</summary>
    public Task<ChequeDto> CancelAsync(Guid id, CancelChequeRequest request, CancellationToken ct) =>
        TransitionAsync(id, ct, cheque =>
        {
            EnsureStatus(cheque, "cancelled", ChequeStatus.Pending, ChequeStatus.Bounced);

            var date = request.Date ?? Today;
            EnsureNotBefore(date, cheque.IssueDate, "the date it was received/issued");
            EnsureNotBefore(date, cheque.BouncedOn, "the bounce date");

            cheque.Status = ChequeStatus.Cancelled;
            cheque.CancelledOn = date;
            cheque.CancelReason = request.Reason.Trim();
            AddEvent(cheque, ChequeStatus.Cancelled, date, Truncate($"Cancelled: {cheque.CancelReason}", 500));
            return Task.CompletedTask;
        });

    private async Task<ChequeDto> TransitionAsync(Guid id, CancellationToken ct, Func<Cheque, Task> apply)
    {
        await db.InTransactionAsync(async () =>
        {
            var cheque = await LockAndLoadAsync(id, ct);
            await apply(cheque);
            await db.SaveChangesAsync(ct);
            return cheque;
        }, ct);

        return await GetAsync(id, ct);
    }

    // ---------- Queries ----------

    public async Task<PagedResult<ChequeDto>> ListAsync(ChequeQuery query, CancellationToken ct)
    {
        var cheques = db.Cheques.AsNoTracking();

        if (query.Direction is { } direction) cheques = cheques.Where(c => c.Direction == direction);
        if (query.Status is { } status) cheques = cheques.Where(c => c.Status == status);
        if (query.PartyId is { } partyId) cheques = cheques.Where(c => c.PartyId == partyId);
        if (query.From is { } from) cheques = cheques.Where(c => c.ChequeDate >= from);
        if (query.To is { } to) cheques = cheques.Where(c => c.ChequeDate <= to);
        if (Search.Pattern(query.Search) is { } pattern)
        {
            cheques = cheques.Where(c =>
                EF.Functions.ILike(c.Number, pattern, Search.Escape) ||
                EF.Functions.ILike(c.ChequeNumber, pattern, Search.Escape) ||
                EF.Functions.ILike(c.BankName, pattern, Search.Escape) ||
                EF.Functions.ILike(c.Party.Name, pattern, Search.Escape));
        }

        var total = await cheques.CountAsync(ct);
        var items = await cheques
            .OrderBy(c => c.ChequeDate).ThenBy(c => c.Number)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(ToDto)
            .ToListAsync(ct);

        return new PagedResult<ChequeDto>(items.Select(WithDays).ToList(), query.Page, query.PageSize, total);
    }

    /// <summary>The cheque with its full history.</summary>
    public async Task<ChequeDto> GetAsync(Guid id, CancellationToken ct)
    {
        var dto = await db.Cheques.AsNoTracking().Where(c => c.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException("Cheque not found.");

        var events = await db.ChequeEvents.AsNoTracking()
            .Where(e => e.ChequeId == id)
            .OrderBy(e => e.CreatedAt)
            .Select(e => new ChequeEventDto(e.Status, e.EventDate, e.Note,
                db.Users.Where(u => u.Id == e.CreatedByUserId).Select(u => u.FullName).FirstOrDefault(),
                e.CreatedAt))
            .ToListAsync(ct);

        return WithDays(dto) with { Events = events };
    }

    /// <summary>What is in hand / outstanding, what is overdue for banking and what falls due in the next few days.</summary>
    public async Task<ChequeSummaryDto> SummaryAsync(int dueWithinDays, CancellationToken ct)
    {
        dueWithinDays = Math.Clamp(dueWithinDays, 0, 90);
        var today = Today;
        var dueUntil = today.AddDays(dueWithinDays);

        var totals = await db.Cheques.AsNoTracking()
            .Where(c => c.Status == ChequeStatus.Pending || c.Status == ChequeStatus.Deposited || c.Status == ChequeStatus.Bounced)
            .GroupBy(c => new { c.Direction, c.Status })
            .Select(g => new { g.Key.Direction, g.Key.Status, Count = g.Count(), Amount = g.Sum(c => c.Amount) })
            .ToListAsync(ct);

        var rows = await db.Cheques.AsNoTracking()
            .Where(c => c.Status == ChequeStatus.Pending && c.ChequeDate <= dueUntil)
            .OrderBy(c => c.ChequeDate).ThenBy(c => c.Number)
            .Select(c => new ChequeSummaryRowDto(c.Id, c.Number, c.Direction, c.PartyId, c.Party.Name,
                c.ChequeNumber, c.BankName, c.ChequeDate, c.Amount, c.Status, 0))
            .ToListAsync(ct);
        rows = rows.Select(r => r with { DaysToChequeDate = r.ChequeDate.DayNumber - today.DayNumber }).ToList();

        ChequeDirectionSummaryDto For(ChequeDirection direction)
        {
            ChequeTotalsDto Totals(ChequeStatus status) =>
                totals.Where(t => t.Direction == direction && t.Status == status)
                    .Select(t => new ChequeTotalsDto(t.Count, t.Amount))
                    .FirstOrDefault() ?? new ChequeTotalsDto(0, 0);

            var mine = rows.Where(r => r.Direction == direction).ToList();
            return new ChequeDirectionSummaryDto(
                Totals(ChequeStatus.Pending),
                Totals(ChequeStatus.Deposited),
                Totals(ChequeStatus.Bounced),
                mine.Where(r => r.ChequeDate < today).Take(MaxSummaryRows).ToList(),
                mine.Where(r => r.ChequeDate >= today).Take(MaxSummaryRows).ToList());
        }

        return new ChequeSummaryDto(today, dueWithinDays, For(ChequeDirection.Received), For(ChequeDirection.Issued));
    }

    // ---------- Helpers ----------

    private async Task<Cheque> LockAndLoadAsync(Guid id, CancellationToken ct)
    {
        await db.LockRowAsync(ChequesTable, id, currentUser.TenantId ?? throw new UnauthorizedException("Not signed in."), ct);
        return await db.Cheques.FirstOrDefaultAsync(c => c.Id == id, ct)
               ?? throw new NotFoundException("Cheque not found.");
    }

    /// <summary>The same leaf can't be in the register twice (unless the earlier entry was cancelled).</summary>
    private async Task EnsureNotDuplicateAsync(ChequeDirection direction, Guid partyId, string bankName, string chequeNumber, Guid? exceptId, CancellationToken ct)
    {
        var existing = await db.Cheques.AsNoTracking()
            .Where(c => c.Direction == direction && c.PartyId == partyId && c.ChequeNumber == chequeNumber
                        && c.Status != ChequeStatus.Cancelled && c.Id != exceptId
                        && c.BankName.ToLower() == bankName.ToLower())
            .Select(c => c.Number)
            .FirstOrDefaultAsync(ct);
        if (existing is not null)
            throw new ConflictException($"Cheque {chequeNumber} ({bankName}) is already in the register as {existing}.");
    }

    private static PartyType PartyTypeFor(ChequeDirection direction) =>
        direction == ChequeDirection.Received ? PartyType.Customer : PartyType.Supplier;

    private static void EnsureStatus(Cheque cheque, string action, params ChequeStatus[] allowed)
    {
        if (!allowed.Contains(cheque.Status))
            throw new BusinessRuleException(
                $"Cheque {cheque.Number} is {cheque.Status}; only {string.Join(" or ", allowed)} cheques can be {action}.");
    }

    private static void EnsureNotBeforeChequeDate(Cheque cheque, DateOnly date, string action)
    {
        if (date < cheque.ChequeDate)
            throw new BusinessRuleException(
                $"Cheque {cheque.Number} is dated {cheque.ChequeDate:yyyy-MM-dd}; it can't be {action} before then.");
    }

    private static void EnsureNotBefore(DateOnly date, DateOnly? floor, string what)
    {
        if (floor is { } f && date < f)
            throw new BusinessRuleException($"Date can't be before {what} ({f:yyyy-MM-dd}).");
    }

    // Added through the DbSet, not cheque.Events: ids are set client-side, so a child found only via
    // the navigation of an already-tracked cheque would be taken for an existing row (Modified).
    private void AddEvent(Cheque cheque, ChequeStatus status, DateOnly date, string? note) =>
        db.ChequeEvents.Add(new ChequeEvent
        {
            Cheque = cheque,
            Status = status,
            EventDate = date,
            Note = note,
            CreatedByUserId = currentUser.UserId,
        });

    private static ChequeDto WithDays(ChequeDto dto) =>
        dto with { DaysToChequeDate = dto.ChequeDate.DayNumber - Today.DayNumber };

    private Expression<Func<Cheque, ChequeDto>> ToDto => c => new ChequeDto(
        c.Id, c.Number, c.Direction, c.PartyId, c.Party.Code, c.Party.Name,
        c.ChequeNumber, c.BankName, c.BranchName, c.ChequeDate, c.IssueDate, c.Amount, c.Status,
        0, // DaysToChequeDate: filled in after the query by WithDays
        c.DepositAccount, c.DepositedOn, c.ClearedOn, c.BouncedOn, c.BounceReason, c.BounceCount,
        c.CancelledOn, c.CancelReason, c.PaymentId, c.Payment != null ? c.Payment.Number : null, c.Note,
        db.Users.Where(u => u.Id == c.CreatedByUserId).Select(u => u.FullName).FirstOrDefault(),
        c.CreatedAt,
        new List<ChequeEventDto>()); // events only on GET by id

    private static string? Join(params string?[] parts)
    {
        var present = parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        return present.Count == 0 ? null : string.Join("; ", present);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

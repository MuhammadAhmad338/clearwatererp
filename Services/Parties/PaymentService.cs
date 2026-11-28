using System.Linq.Expressions;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Parties;

/// <summary>
/// Receipts from customers and payments to suppliers. For now a payment counts against the
/// overall balance. When invoicing arrives, payments will also be matched to specific invoices.
/// </summary>
public sealed class PaymentService(
    AppDbContext db,
    PartyService parties,
    PartyLedgerService ledger,
    NumberingService numbering,
    ICurrentUser currentUser)
{
    public const string PaymentReference = "Payment";

    public async Task<PaymentDto> RecordAsync(PartyType type, Guid partyId, RecordPaymentRequest request, CancellationToken ct)
    {
        var party = await parties.FindAsync(type, partyId, ct);

        var payment = await db.InTransactionAsync(async () =>
        {
            var payment = await AddAsync(party, request.Amount, request.Method,
                request.PaymentDate ?? PartyLedgerService.Today, request.Reference, request.Note, ct);
            await db.SaveChangesAsync(ct);
            return payment;
        }, ct);

        return await GetAsync(type, payment.Id, ct);
    }

    /// <summary>
    /// Cancels a payment entered by mistake. The payment is kept and marked void, and a reversing
    /// ledger entry dated today puts the balance back. Payments created by clearing a cheque are
    /// undone by bouncing the cheque instead.
    /// </summary>
    public async Task<PaymentDto> VoidAsync(PartyType type, Guid partyId, Guid paymentId, VoidPaymentRequest request, CancellationToken ct)
    {
        var party = await parties.FindAsync(type, partyId, ct);
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == paymentId && p.PartyId == partyId, ct)
                      ?? throw new NotFoundException("Payment not found.");
        if (await db.Cheques.AnyAsync(c => c.PaymentId == payment.Id, ct))
            throw new BusinessRuleException($"Payment {payment.Number} came from a cheque. Mark the cheque as bounced instead.");

        Void(party, payment, request.Reason);

        await db.SaveChangesAsync(ct); // one SaveChanges = payment flag and reversal commit together
        return await GetAsync(type, payment.Id, ct);
    }

    /// <summary>
    /// Adds a payment and its ledger entry to the context without saving. Call inside a transaction
    /// (the number comes from NumberingService). Used by RecordAsync and by cheque clearing.
    /// </summary>
    internal async Task<Payment> AddAsync(Party party, decimal amount, PaymentMethod method, DateOnly date,
        string? reference, string? note, CancellationToken ct)
    {
        var series = party.Type == PartyType.Customer ? DocumentSeries.CustomerReceipt : DocumentSeries.SupplierPayment;
        var payment = new Payment
        {
            Number = await numbering.NextAsync(series, ct),
            PartyId = party.Id,
            PaymentDate = date,
            Amount = amount,
            Method = method,
            Reference = Clean(reference),
            Note = Clean(note),
            CreatedByUserId = currentUser.UserId,
        };
        db.Payments.Add(payment);

        // A payment always reduces what is owed (receipt from customer / payment to supplier).
        // Paying more than the balance is allowed; the extra becomes an advance.
        ledger.Post(party, LedgerEntryType.Payment, -payment.Amount, payment.PaymentDate,
            PaymentReference, payment.Id, payment.Number, Describe(payment));
        return payment;
    }

    /// <summary>Marks a payment void and posts the reversal (dated today unless given), without saving.</summary>
    internal void Void(Party party, Payment payment, string reason, DateOnly? reversalDate = null)
    {
        if (payment.IsVoided)
            throw new BusinessRuleException($"Payment {payment.Number} is already void.");

        payment.IsVoided = true;
        payment.VoidedAt = DateTime.UtcNow;
        payment.VoidReason = reason.Trim();

        ledger.Post(party, LedgerEntryType.PaymentVoid, payment.Amount, reversalDate ?? PartyLedgerService.Today,
            PaymentReference, payment.Id, payment.Number, Truncate($"Void {payment.Number}: {payment.VoidReason}", 500));
    }

    public async Task<PagedResult<PaymentDto>> ListAsync(PartyType type, PaymentQuery query, CancellationToken ct)
    {
        var payments = Query(type);

        if (query.PartyId is { } partyId) payments = payments.Where(p => p.PartyId == partyId);
        if (!query.IncludeVoided) payments = payments.Where(p => !p.IsVoided);
        if (query.Method is { } method) payments = payments.Where(p => p.Method == method);
        if (query.From is { } from) payments = payments.Where(p => p.PaymentDate >= from);
        if (query.To is { } to) payments = payments.Where(p => p.PaymentDate <= to);

        var total = await payments.CountAsync(ct);
        var items = await payments
            .OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Number)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(ToDto)
            .ToListAsync(ct);

        return new PagedResult<PaymentDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<PaymentDto> GetAsync(PartyType type, Guid paymentId, CancellationToken ct) =>
        await Query(type).Where(p => p.Id == paymentId).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Payment not found.");

    private IQueryable<Payment> Query(PartyType type) =>
        db.Payments.AsNoTracking().Where(p => p.Party.Type == type);

    private Expression<Func<Payment, PaymentDto>> ToDto => p => new PaymentDto(
        p.Id, p.Number, p.PartyId, p.Party.Code, p.Party.Name, p.PaymentDate, p.Amount, p.Method,
        p.Reference, p.Note, p.IsVoided, p.VoidedAt, p.VoidReason,
        db.Users.Where(u => u.Id == p.CreatedByUserId).Select(u => u.FullName).FirstOrDefault(),
        p.CreatedAt);

    private static string Describe(Payment p) =>
        p.Reference is null ? $"{p.Method} payment" : $"{p.Method} payment, ref {p.Reference}";

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

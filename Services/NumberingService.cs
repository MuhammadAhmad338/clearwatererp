using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Middleware;

namespace ClearwaterERP.Api.Services;

/// <summary>Every numbered document type, so prefixes live in one place.</summary>
public static class DocumentSeries
{
    public static readonly Series CustomerCode = new("customer-code", "C-");
    public static readonly Series SupplierCode = new("supplier-code", "S-");
    public static readonly Series CustomerReceipt = new("customer-receipt", "RCPT-");
    public static readonly Series SupplierPayment = new("supplier-payment", "PAY-");
    public static readonly Series PurchaseOrder = new("purchase-order", "PO-");
    public static readonly Series PurchaseBill = new("purchase-bill", "BILL-");
    public static readonly Series PurchaseReturn = new("purchase-return", "PRET-");
    public static readonly Series SalesOrder = new("sales-order", "SO-");
    public static readonly Series DeliveryChallan = new("delivery-challan", "DC-");
    public static readonly Series SalesInvoice = new("sales-invoice", "INV-");
    public static readonly Series SalesReturn = new("sales-return", "SRET-");
    public static readonly Series BillOfMaterials = new("bom-code", "BOM-");
    public static readonly Series ProductionOrder = new("production-order", "PRD-");
    public static readonly Series ChequeReceived = new("cheque-received", "CHR-");
    public static readonly Series ChequeIssued = new("cheque-issued", "CHI-");
    public static readonly Series EmployeeCode = new("employee-code", "E-");
    public static readonly Series EmployeeLoan = new("employee-loan", "LOAN-");
    public static readonly Series PayRun = new("pay-run", "SAL-");

    public sealed record Series(string Name, string Prefix);
}

/// <summary>
/// Hands out per-company sequential numbers: RCPT-00001, RCPT-00002...
/// Call it inside the same transaction that saves the document. The counter row stays locked
/// until that transaction commits, so a failed save gives the number back and leaves no gap.
/// </summary>
public sealed class NumberingService(AppDbContext db, ICurrentUser currentUser)
{
    private const string NextSql = """
        INSERT INTO document_sequences (id, tenant_id, name, last_value, created_at)
        VALUES (@id, @tenant_id, @name, 1, now())
        ON CONFLICT (tenant_id, name)
        DO UPDATE SET last_value = document_sequences.last_value + 1, updated_at = now()
        RETURNING last_value
        """;

    public async Task<string> NextAsync(DocumentSeries.Series series, CancellationToken ct, int digits = 5)
    {
        var tenantId = currentUser.TenantId ?? throw new UnauthorizedException("Not signed in.");
        var value = (long)(await db.ExecuteScalarAsync(NextSql, ct,
            ("id", Guid.CreateVersion7()),
            ("tenant_id", tenantId),
            ("name", series.Name)))!;

        return series.Prefix + value.ToString().PadLeft(digits, '0');
    }
}

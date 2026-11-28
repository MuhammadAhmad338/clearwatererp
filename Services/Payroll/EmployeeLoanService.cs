using System.Linq.Expressions;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Payroll;

/// <summary>
/// Salary advances and loans to employees. They are recovered through payslips: each new pay run
/// pre-fills the instalment, and finalising the run adds it to Recovered (PayRunService does that).
/// </summary>
public sealed class EmployeeLoanService(AppDbContext db, EmployeeService employees, NumberingService numbering, ICurrentUser currentUser)
{
    private const string LoansTable = "employee_loans";

    public async Task<EmployeeLoanDto> CreateAsync(CreateEmployeeLoanRequest request, CancellationToken ct)
    {
        var employee = await employees.FindAsync(request.EmployeeId, ct);
        var loanDate = request.LoanDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
        if (employee.LeftOn is { } left && loanDate > left)
            throw new BusinessRuleException($"{employee.Name} left on {left:yyyy-MM-dd}.");

        var loan = await db.InTransactionAsync(async () =>
        {
            var loan = new EmployeeLoan
            {
                Number = await numbering.NextAsync(DocumentSeries.EmployeeLoan, ct),
                EmployeeId = employee.Id,
                Type = request.Type,
                LoanDate = loanDate,
                Amount = request.Amount,
                InstalmentAmount = request.InstalmentAmount ?? request.Amount,
                Method = request.Method,
                Reference = Clean(request.Reference),
                Note = Clean(request.Note),
                CreatedByUserId = currentUser.UserId,
            };
            db.EmployeeLoans.Add(loan);
            await db.SaveChangesAsync(ct);
            return loan;
        }, ct);

        return await GetAsync(loan.Id, ct);
    }

    public async Task<EmployeeLoanDto> UpdateInstalmentAsync(Guid id, UpdateLoanInstalmentRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var loan = await LockAndLoadAsync(id, ct);
            if (loan.Status != EmployeeLoanStatus.Active)
                throw new BusinessRuleException($"{loan.Number} is {loan.Status}.");
            if (request.InstalmentAmount > loan.Amount)
                throw new BusinessRuleException("Instalment can't be more than the loan amount.");

            loan.InstalmentAmount = request.InstalmentAmount;
            await db.SaveChangesAsync(ct);
            return loan;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Only before anything was recovered, and once no draft pay run plans to recover it.</summary>
    public async Task<EmployeeLoanDto> CancelAsync(Guid id, CancelEmployeeLoanRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var loan = await LockAndLoadAsync(id, ct);
            if (loan.Status != EmployeeLoanStatus.Active)
                throw new BusinessRuleException($"{loan.Number} is {loan.Status}.");
            if (loan.Recovered > 0)
                throw new BusinessRuleException($"{loan.Number} is already partly recovered and can't be cancelled.");
            if (await db.PayslipLoanRecoveries.AnyAsync(r => r.LoanId == id, ct))
                throw new BusinessRuleException($"A draft pay run recovers {loan.Number}. Remove it from that payslip first.");

            loan.Status = EmployeeLoanStatus.Cancelled;
            loan.CancelledOn = DateOnly.FromDateTime(DateTime.UtcNow);
            loan.CancelReason = request.Reason.Trim();
            await db.SaveChangesAsync(ct);
            return loan;
        }, ct);

        return await GetAsync(id, ct);
    }

    public async Task<PagedResult<EmployeeLoanDto>> ListAsync(EmployeeLoanQuery query, CancellationToken ct)
    {
        var loans = db.EmployeeLoans.AsNoTracking();
        if (query.EmployeeId is { } employeeId) loans = loans.Where(l => l.EmployeeId == employeeId);
        if (query.Status is { } status) loans = loans.Where(l => l.Status == status);
        if (query.Type is { } type) loans = loans.Where(l => l.Type == type);

        var total = await loans.CountAsync(ct);
        var items = await loans
            .OrderByDescending(l => l.LoanDate).ThenByDescending(l => l.Number)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(ToDto)
            .ToListAsync(ct);
        return new PagedResult<EmployeeLoanDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<EmployeeLoanDto> GetAsync(Guid id, CancellationToken ct)
    {
        var dto = await db.EmployeeLoans.AsNoTracking().Where(l => l.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException("Loan not found.");

        var recoveries = await db.PayslipLoanRecoveries.AsNoTracking()
            .Where(r => r.LoanId == id)
            .OrderBy(r => r.Payslip.PayRun.PeriodStart)
            .Select(r => new LoanRecoveryDto(r.Payslip.PayRunId, r.Payslip.PayRun.Number,
                r.Payslip.PayRun.PeriodStart, r.Payslip.PayRun.PeriodEnd, r.Payslip.PayRun.Status, r.Amount))
            .ToListAsync(ct);

        return dto with { Recoveries = recoveries };
    }

    private async Task<EmployeeLoan> LockAndLoadAsync(Guid id, CancellationToken ct)
    {
        await db.LockRowAsync(LoansTable, id, currentUser.TenantId ?? throw new UnauthorizedException("Not signed in."), ct);
        return await db.EmployeeLoans.FirstOrDefaultAsync(l => l.Id == id, ct)
               ?? throw new NotFoundException("Loan not found.");
    }

    private Expression<Func<EmployeeLoan, EmployeeLoanDto>> ToDto => l => new EmployeeLoanDto(
        l.Id, l.Number, l.EmployeeId, l.Employee.Code, l.Employee.Name, l.Type, l.LoanDate,
        l.Amount, l.InstalmentAmount, l.Recovered, l.Status == EmployeeLoanStatus.Cancelled ? 0 : l.Amount - l.Recovered,
        db.PayslipLoanRecoveries.Where(r => r.LoanId == l.Id && r.Payslip.PayRun.Status == PayRunStatus.Draft).Sum(r => r.Amount),
        l.Status, l.Method, l.Reference, l.Note, l.CancelledOn, l.CancelReason,
        db.Users.Where(u => u.Id == l.CreatedByUserId).Select(u => u.FullName).FirstOrDefault(),
        l.CreatedAt,
        new List<LoanRecoveryDto>()); // filled on GET by id

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

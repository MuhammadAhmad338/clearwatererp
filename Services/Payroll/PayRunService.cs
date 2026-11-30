using System.Linq.Expressions;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.DTOs;
using ClearwaterERP.Api.Entities;
using ClearwaterERP.Api.Middleware;
using Microsoft.EntityFrameworkCore;

namespace ClearwaterERP.Api.Services.Payroll;

/// <summary>
/// Salary sheets. Draft → (edit absent days, overtime, bonus, recoveries) → Finalised → payslips marked paid.
/// A finalised run with nothing paid can be reopened, which takes its loan recoveries back off the loans.
///
/// Pay for one payslip (see <see cref="Payslip"/>):
///   per-day rate    = Salary ÷ calendar days in the period (days in the month, or 7)
///   gross           = Salary − per-day × absent days + overtime hours × OT rate + bonus
///   net             = gross − loan recoveries − other deductions   (never below zero)
/// </summary>
public sealed class PayRunService(AppDbContext db, NumberingService numbering, ICurrentUser currentUser)
{
    private const string PayRunsTable = "pay_runs";
    private const string LoansTable = "employee_loans";

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private Guid TenantId => currentUser.TenantId ?? throw new UnauthorizedException("Not signed in.");

    // ---------- Pay runs ----------

    public async Task<PayRunDto> CreateAsync(CreatePayRunRequest request, CancellationToken ct)
    {
        var (start, end) = Period(request.Frequency, request.PeriodStart);

        var overlapping = await db.PayRuns.AsNoTracking()
            .Where(r => r.Frequency == request.Frequency && r.PeriodStart <= end && r.PeriodEnd >= start)
            .Select(r => r.Number)
            .FirstOrDefaultAsync(ct);
        if (overlapping is not null)
            throw new ConflictException($"{overlapping} already covers part of {start:yyyy-MM-dd} to {end:yyyy-MM-dd}.");

        var run = await db.InTransactionAsync(async () =>
        {
            var run = new PayRun
            {
                Number = await numbering.NextAsync(DocumentSeries.PayRun, ct),
                Frequency = request.Frequency,
                PeriodStart = start,
                PeriodEnd = end,
                Note = Clean(request.Note),
                CreatedByUserId = currentUser.UserId,
            };
            db.PayRuns.Add(run);

            var employees = await EligibleEmployees(run).ToListAsync(ct);
            if (employees.Count == 0)
                throw new BusinessRuleException($"No {request.Frequency.ToString().ToLower()} employees worked between {start:yyyy-MM-dd} and {end:yyyy-MM-dd}.");

            foreach (var employee in employees)
                await AddPayslipAsync(run, employee, ct);

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.IsUniqueViolation())
            {
                throw new ConflictException("A pay run for this period already exists.");
            }
            return run;
        }, ct);

        return await GetAsync(run.Id, ct);
    }

    /// <summary>
    /// Draft runs: picks up employee changes made since the run was created. New employees are added,
    /// those no longer eligible are removed, and salary / OT rate / name are re-copied. Absent days,
    /// overtime hours, bonus, deductions and recoveries already entered are kept.
    /// </summary>
    public async Task<PayRunDto> RefreshAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var run = await LockAndLoadAsync(id, ct);
            EnsureDraft(run);

            var employees = await EligibleEmployees(run).ToListAsync(ct);
            var byId = employees.ToDictionary(e => e.Id);

            foreach (var payslip in run.Payslips.ToList())
            {
                if (!byId.TryGetValue(payslip.EmployeeId, out var employee))
                {
                    db.Payslips.Remove(payslip);
                    continue;
                }
                Snapshot(payslip, employee);
                Compute(payslip, payslip.Recoveries.Sum(r => r.Amount));
                EnsureNetNotNegative(payslip);
            }

            var existing = run.Payslips.Select(p => p.EmployeeId).ToHashSet();
            foreach (var employee in employees.Where(e => !existing.Contains(e.Id)))
                await AddPayslipAsync(run, employee, ct);

            await db.SaveChangesAsync(ct);
            return run;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Draft runs only.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var run = await LockAndLoadAsync(id, ct);
            EnsureDraft(run);
            db.PayRuns.Remove(run); // payslips and their recovery lines cascade
            await db.SaveChangesAsync(ct);
            return run;
        }, ct);
    }

    /// <summary>Locks the run and counts its recoveries against the loans (settling any that reach zero).</summary>
    public async Task<PayRunDto> FinaliseAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var run = await LockAndLoadAsync(id, ct);
            EnsureDraft(run);
            if (run.Payslips.Count == 0)
                throw new BusinessRuleException($"{run.Number} has no payslips.");

            var recoveries = run.Payslips.SelectMany(p => p.Recoveries).ToList();
            var loans = await LockLoansAsync(recoveries.Select(r => r.LoanId), ct);
            foreach (var recovery in recoveries)
            {
                var loan = loans[recovery.LoanId];
                if (loan.Status != EmployeeLoanStatus.Active)
                    throw new BusinessRuleException($"{loan.Number} is {loan.Status}; remove it from the payslip.");
                if (loan.Recovered + recovery.Amount > loan.Amount)
                    throw new BusinessRuleException(
                        $"{loan.Number} has only {loan.Amount - loan.Recovered:0.00} left to recover; reduce it on the payslip.");

                loan.Recovered += recovery.Amount;
                if (loan.Recovered == loan.Amount) loan.Status = EmployeeLoanStatus.Settled;
            }

            run.Status = PayRunStatus.Finalised;
            run.FinalisedAt = DateTime.UtcNow;
            run.FinalisedByUserId = currentUser.UserId;
            await db.SaveChangesAsync(ct);
            return run;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Finalised → Draft, only while no payslip is marked paid. Takes the recoveries back off the loans.</summary>
    public async Task<PayRunDto> ReopenAsync(Guid id, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var run = await LockAndLoadAsync(id, ct);
            if (run.Status != PayRunStatus.Finalised)
                throw new BusinessRuleException($"{run.Number} is not finalised.");
            if (run.Payslips.Any(p => p.PaidOn is not null))
                throw new BusinessRuleException($"{run.Number} has paid payslips. Mark them unpaid first.");

            var recoveries = run.Payslips.SelectMany(p => p.Recoveries).ToList();
            var loans = await LockLoansAsync(recoveries.Select(r => r.LoanId), ct);
            foreach (var recovery in recoveries)
            {
                var loan = loans[recovery.LoanId];
                loan.Recovered -= recovery.Amount;
                if (loan.Status == EmployeeLoanStatus.Settled) loan.Status = EmployeeLoanStatus.Active;
            }

            run.Status = PayRunStatus.Draft;
            run.FinalisedAt = null;
            run.FinalisedByUserId = null;
            await db.SaveChangesAsync(ct);
            return run;
        }, ct);

        return await GetAsync(id, ct);
    }

    /// <summary>Marks every unpaid payslip in a finalised run as paid the same way (e.g. all cash on the 1st).</summary>
    public async Task<PayRunDto> MarkAllPaidAsync(Guid id, MarkPayslipPaidRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var run = await LockAndLoadAsync(id, ct);
            EnsureFinalised(run);
            var unpaid = run.Payslips.Where(p => p.PaidOn is null).ToList();
            if (unpaid.Count == 0)
                throw new BusinessRuleException($"Every payslip in {run.Number} is already paid.");

            foreach (var payslip in unpaid) MarkPaid(payslip, request);
            await db.SaveChangesAsync(ct);
            return run;
        }, ct);

        return await GetAsync(id, ct);
    }

    // ---------- Payslips ----------

    /// <summary>Draft runs: enter absent days, overtime, bonus, other deductions and loan recoveries.</summary>
    public async Task<PayslipDto> UpdatePayslipAsync(Guid runId, Guid payslipId, UpdatePayslipRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var run = await LockAndLoadAsync(runId, ct);
            EnsureDraft(run);
            var payslip = run.Payslips.FirstOrDefault(p => p.Id == payslipId)
                          ?? throw new NotFoundException("Payslip not found.");

            if (request.AbsentDays > payslip.DaysInPeriod)
                throw new BusinessRuleException($"Absent days can't be more than the {payslip.DaysInPeriod} days in the period.");

            payslip.AbsentDays = request.AbsentDays;
            payslip.OvertimeHours = request.OvertimeHours;
            payslip.Bonus = request.Bonus;
            payslip.OtherDeductions = request.OtherDeductions;
            payslip.Note = Clean(request.Note);

            var recoveryTotal = payslip.Recoveries.Sum(r => r.Amount);
            if (request.Recoveries is { } lines)
                recoveryTotal = await ReplaceRecoveriesAsync(payslip, lines, ct);

            Compute(payslip, recoveryTotal);
            EnsureNetNotNegative(payslip);
            await db.SaveChangesAsync(ct);
            return payslip;
        }, ct);

        return await GetPayslipAsync(payslipId, ct);
    }

    public async Task<PayslipDto> MarkPayslipPaidAsync(Guid runId, Guid payslipId, MarkPayslipPaidRequest request, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var run = await LockAndLoadAsync(runId, ct);
            EnsureFinalised(run);
            var payslip = run.Payslips.FirstOrDefault(p => p.Id == payslipId)
                          ?? throw new NotFoundException("Payslip not found.");
            if (payslip.PaidOn is not null)
                throw new BusinessRuleException($"{payslip.EmployeeName}'s payslip is already marked paid.");

            MarkPaid(payslip, request);
            await db.SaveChangesAsync(ct);
            return payslip;
        }, ct);

        return await GetPayslipAsync(payslipId, ct);
    }

    public async Task<PayslipDto> MarkPayslipUnpaidAsync(Guid runId, Guid payslipId, CancellationToken ct)
    {
        await db.InTransactionAsync(async () =>
        {
            var run = await LockAndLoadAsync(runId, ct);
            var payslip = run.Payslips.FirstOrDefault(p => p.Id == payslipId)
                          ?? throw new NotFoundException("Payslip not found.");
            if (payslip.PaidOn is null)
                throw new BusinessRuleException($"{payslip.EmployeeName}'s payslip is not marked paid.");

            payslip.PaidOn = null;
            payslip.PaidMethod = null;
            payslip.PaidReference = null;
            await db.SaveChangesAsync(ct);
            return payslip;
        }, ct);

        return await GetPayslipAsync(payslipId, ct);
    }

    // ---------- Queries ----------

    public async Task<PagedResult<PayRunSummaryDto>> ListAsync(PayRunQuery query, CancellationToken ct)
    {
        var runs = db.PayRuns.AsNoTracking();
        if (query.Frequency is { } frequency) runs = runs.Where(r => r.Frequency == frequency);
        if (query.Status is { } status) runs = runs.Where(r => r.Status == status);
        if (query.Year is { } year) runs = runs.Where(r => r.PeriodStart >= new DateOnly(year, 1, 1) && r.PeriodStart <= new DateOnly(year, 12, 31));

        var total = await runs.CountAsync(ct);
        var items = await runs
            .OrderByDescending(r => r.PeriodStart).ThenBy(r => r.Frequency)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(ToSummary)
            .ToListAsync(ct);
        return new PagedResult<PayRunSummaryDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<PayRunDto> GetAsync(Guid id, CancellationToken ct)
    {
        var summary = await db.PayRuns.AsNoTracking().Where(r => r.Id == id).Select(ToSummary).FirstOrDefaultAsync(ct)
                      ?? throw new NotFoundException("Pay run not found.");
        var extra = await db.PayRuns.AsNoTracking().Where(r => r.Id == id)
            .Select(r => new
            {
                r.Note,
                r.FinalisedAt,
                FinalisedBy = db.Users.Where(u => u.Id == r.FinalisedByUserId).Select(u => u.FullName).FirstOrDefault(),
                CreatedBy = db.Users.Where(u => u.Id == r.CreatedByUserId).Select(u => u.FullName).FirstOrDefault(),
            })
            .FirstAsync(ct);
        var payslips = await db.Payslips.AsNoTracking()
            .Where(p => p.PayRunId == id)
            .OrderBy(p => p.EmployeeName)
            .Select(ToPayslipDto)
            .ToListAsync(ct);

        return new PayRunDto(summary, extra.Note, extra.FinalisedAt, extra.FinalisedBy, extra.CreatedBy, payslips);
    }

    /// <summary>Payslips across runs, newest period first, e.g. one employee's salary history.</summary>
    public async Task<PagedResult<PayslipDto>> ListPayslipsAsync(PayslipQuery query, CancellationToken ct)
    {
        var payslips = db.Payslips.AsNoTracking();
        if (query.EmployeeId is { } employeeId) payslips = payslips.Where(p => p.EmployeeId == employeeId);
        if (query.RunStatus is { } status) payslips = payslips.Where(p => p.PayRun.Status == status);
        if (query.IsPaid is { } paid) payslips = payslips.Where(p => (p.PaidOn != null) == paid);

        var total = await payslips.CountAsync(ct);
        var items = await payslips
            .OrderByDescending(p => p.PayRun.PeriodStart).ThenBy(p => p.EmployeeName)
            .Skip(query.Skip).Take(query.PageSize)
            .Select(ToPayslipDto)
            .ToListAsync(ct);
        return new PagedResult<PayslipDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<PayslipDto> GetPayslipAsync(Guid id, CancellationToken ct) =>
        await db.Payslips.AsNoTracking().Where(p => p.Id == id).Select(ToPayslipDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Payslip not found.");

    // ---------- Calculation ----------

    private static (DateOnly Start, DateOnly End) Period(PayFrequency frequency, DateOnly date) => frequency switch
    {
        PayFrequency.Monthly => (new DateOnly(date.Year, date.Month, 1),
            new DateOnly(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month))),
        PayFrequency.Weekly => (date, date.AddDays(6)),
        _ => throw new ArgumentOutOfRangeException(nameof(frequency)),
    };

    private IQueryable<Employee> EligibleEmployees(PayRun run) =>
        db.Employees.Where(e => e.PayFrequency == run.Frequency
                                && e.JoinDate <= run.PeriodEnd
                                && (e.LeftOn == null || e.LeftOn >= run.PeriodStart));

    private async Task AddPayslipAsync(PayRun run, Employee employee, CancellationToken ct)
    {
        var days = run.PeriodEnd.DayNumber - run.PeriodStart.DayNumber + 1;

        // Days before joining or after leaving are unpaid.
        var notEmployed = Math.Max(0, employee.JoinDate.DayNumber - run.PeriodStart.DayNumber)
                          + (employee.LeftOn is { } left ? Math.Max(0, run.PeriodEnd.DayNumber - left.DayNumber) : 0);

        var payslip = new Payslip
        {
            PayRun = run,
            EmployeeCode = "",
            EmployeeName = "",
            DaysInPeriod = days,
            AbsentDays = Math.Min(notEmployed, days),
        };
        Snapshot(payslip, employee);
        db.Payslips.Add(payslip);

        // Pre-fill each active loan's instalment, never more than what's left (after other drafts) or than the pay can cover.
        Compute(payslip, 0);
        var room = payslip.GrossPay;
        var loans = await db.EmployeeLoans
            .Where(l => l.EmployeeId == employee.Id && l.Status == EmployeeLoanStatus.Active && l.LoanDate <= run.PeriodEnd)
            .OrderBy(l => l.LoanDate).ThenBy(l => l.Number)
            .Select(l => new
            {
                l.Id,
                l.InstalmentAmount,
                Left = l.Amount - l.Recovered
                       - db.PayslipLoanRecoveries.Where(r => r.LoanId == l.Id && r.Payslip.PayRun.Status == PayRunStatus.Draft).Sum(r => r.Amount),
            })
            .ToListAsync(ct);

        var total = 0m;
        foreach (var loan in loans)
        {
            var amount = Math.Min(Math.Min(loan.InstalmentAmount, loan.Left), room - total);
            if (amount <= 0) continue;
            db.PayslipLoanRecoveries.Add(new PayslipLoanRecovery { Payslip = payslip, LoanId = loan.Id, Amount = amount });
            total += amount;
        }
        Compute(payslip, total);
    }

    private static void Snapshot(Payslip payslip, Employee employee)
    {
        payslip.EmployeeId = employee.Id;
        payslip.EmployeeCode = employee.Code;
        payslip.EmployeeName = employee.Name;
        payslip.Designation = employee.Designation;
        payslip.Salary = employee.Salary;
        payslip.OvertimeRatePerHour = employee.OvertimeRatePerHour;
    }

    private static void Compute(Payslip p, decimal loanRecovery)
    {
        p.AbsentDeduction = Math.Min(p.Salary, Round(p.Salary / p.DaysInPeriod * p.AbsentDays));
        p.OvertimeAmount = Round(p.OvertimeHours * p.OvertimeRatePerHour);
        p.GrossPay = p.Salary - p.AbsentDeduction + p.OvertimeAmount + p.Bonus;
        p.LoanRecovery = loanRecovery;
        p.NetPay = p.GrossPay - p.LoanRecovery - p.OtherDeductions;
    }

    private static void EnsureNetNotNegative(Payslip p)
    {
        if (p.NetPay < 0)
            throw new BusinessRuleException(
                $"{p.EmployeeName}: deductions ({p.LoanRecovery + p.OtherDeductions:0.00}) are more than gross pay ({p.GrossPay:0.00}).");
    }

    /// <summary>Replaces a draft payslip's recovery lines. Returns the new total.</summary>
    private async Task<decimal> ReplaceRecoveriesAsync(Payslip payslip, IReadOnlyList<PayslipRecoveryLine> lines, CancellationToken ct)
    {
        var wanted = lines.Where(l => l.Amount > 0).ToList();
        var loanIds = wanted.Select(l => l.LoanId).ToList();
        var loans = await db.EmployeeLoans.AsNoTracking()
            .Where(l => loanIds.Contains(l.Id))
            .Select(l => new
            {
                l.Id,
                l.Number,
                l.EmployeeId,
                l.Status,
                Left = l.Amount - l.Recovered
                       - db.PayslipLoanRecoveries
                           .Where(r => r.LoanId == l.Id && r.PayslipId != payslip.Id && r.Payslip.PayRun.Status == PayRunStatus.Draft)
                           .Sum(r => r.Amount),
            })
            .ToDictionaryAsync(l => l.Id, ct);

        foreach (var line in wanted)
        {
            if (!loans.TryGetValue(line.LoanId, out var loan) || loan.EmployeeId != payslip.EmployeeId)
                throw new BusinessRuleException($"Loan {line.LoanId} doesn't belong to {payslip.EmployeeName}.");
            if (loan.Status != EmployeeLoanStatus.Active)
                throw new BusinessRuleException($"{loan.Number} is {loan.Status}.");
            if (line.Amount > loan.Left)
                throw new BusinessRuleException($"{loan.Number} has only {loan.Left:0.00} left to recover.");
        }

        // Update in place rather than delete + insert, so the (payslip, loan) unique index never sees two rows.
        var amounts = wanted.ToDictionary(l => l.LoanId, l => l.Amount);
        foreach (var existing in payslip.Recoveries.ToList())
        {
            if (amounts.Remove(existing.LoanId, out var amount)) existing.Amount = amount;
            else db.PayslipLoanRecoveries.Remove(existing);
        }
        foreach (var (loanId, amount) in amounts)
            db.PayslipLoanRecoveries.Add(new PayslipLoanRecovery { Payslip = payslip, LoanId = loanId, Amount = amount });

        return wanted.Sum(l => l.Amount);
    }

    private static void MarkPaid(Payslip payslip, MarkPayslipPaidRequest request)
    {
        payslip.PaidOn = request.PaidOn ?? Today;
        payslip.PaidMethod = request.Method;
        payslip.PaidReference = Clean(request.Reference);
    }

    // ---------- Helpers ----------

    private async Task<PayRun> LockAndLoadAsync(Guid id, CancellationToken ct)
    {
        await db.LockRowAsync(PayRunsTable, id, TenantId, ct);
        return await db.PayRuns.Include(r => r.Payslips).ThenInclude(p => p.Recoveries)
                   .FirstOrDefaultAsync(r => r.Id == id, ct)
               ?? throw new NotFoundException("Pay run not found.");
    }

    private async Task<Dictionary<Guid, EmployeeLoan>> LockLoansAsync(IEnumerable<Guid> loanIds, CancellationToken ct)
    {
        var ids = loanIds.Distinct().ToList();
        if (ids.Count == 0) return [];
        await db.LockRowsAsync(LoansTable, ids, TenantId, ct);
        return await db.EmployeeLoans.Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
    }

    private static void EnsureDraft(PayRun run)
    {
        if (run.Status != PayRunStatus.Draft)
            throw new BusinessRuleException($"{run.Number} is finalised. Reopen it to make changes.");
    }

    private static void EnsureFinalised(PayRun run)
    {
        if (run.Status != PayRunStatus.Finalised)
            throw new BusinessRuleException($"{run.Number} is still a draft. Finalise it before marking salaries paid.");
    }

    private static readonly Expression<Func<PayRun, PayRunSummaryDto>> ToSummary = r => new PayRunSummaryDto(
        r.Id, r.Number, r.Frequency, r.PeriodStart, r.PeriodEnd, r.Status,
        r.Payslips.Count,
        r.Payslips.Sum(p => p.GrossPay),
        r.Payslips.Sum(p => p.LoanRecovery),
        r.Payslips.Sum(p => p.OtherDeductions),
        r.Payslips.Sum(p => p.NetPay),
        r.Payslips.Count(p => p.PaidOn != null),
        r.Payslips.Where(p => p.PaidOn != null).Sum(p => p.NetPay),
        r.CreatedAt);

    private static readonly Expression<Func<Payslip, PayslipDto>> ToPayslipDto = p => new PayslipDto(
        p.Id, p.PayRunId, p.PayRun.Number, p.PayRun.Frequency, p.PayRun.PeriodStart, p.PayRun.PeriodEnd, p.PayRun.Status,
        p.EmployeeId, p.EmployeeCode, p.EmployeeName, p.Designation,
        p.Salary, p.DaysInPeriod, p.AbsentDays, p.AbsentDeduction,
        p.OvertimeHours, p.OvertimeRatePerHour, p.OvertimeAmount,
        p.Bonus, p.GrossPay, p.LoanRecovery, p.OtherDeductions, p.NetPay, p.Note,
        p.PaidOn != null, p.PaidOn, p.PaidMethod, p.PaidReference,
        p.Recoveries.OrderBy(r => r.Loan.Number)
            .Select(r => new PayslipRecoveryDto(r.LoanId, r.Loan.Number, r.Loan.Type, r.Amount))
            .ToList());

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

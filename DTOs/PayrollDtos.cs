using ClearwaterERP.Api.Entities;

namespace ClearwaterERP.Api.DTOs;

// ---------- Employees ----------

/// <summary>IsActive: has not left (LeftOn empty or today or later). LoanBalance: still to recover across active loans.</summary>
public record EmployeeDto(
    Guid Id,
    string Code,
    string Name,
    string? NationalId,
    string? Phone,
    string? Address,
    string? Designation,
    string? Department,
    DateOnly JoinDate,
    DateOnly? LeftOn,
    bool IsActive,
    PayFrequency PayFrequency,
    decimal Salary,
    decimal OvertimeRatePerHour,
    string? BankAccount,
    string? Notes,
    decimal LoanBalance,
    DateTime CreatedAt);

/// <summary>
/// Salary is per period: per month for Monthly staff, per week for Weekly staff.
/// Code: leave empty to get the next E-00001 (on update, empty keeps the current code).
/// Salary changes apply to pay runs created (or refreshed) afterwards.
/// </summary>
public record SaveEmployeeRequest(
    string? Code,
    string Name,
    string? NationalId,
    string? Phone,
    string? Address,
    string? Designation,
    string? Department,
    DateOnly JoinDate,
    DateOnly? LeftOn,
    PayFrequency PayFrequency,
    decimal Salary,
    decimal OvertimeRatePerHour,
    string? BankAccount,
    string? Notes);

public class EmployeeQuery : PagedQuery
{
    /// <summary>Matches name, code, phone, national id or designation.</summary>
    public string? Search { get; set; }
    public string? Department { get; set; }
    public PayFrequency? PayFrequency { get; set; }
    /// <summary>Also list employees who have left.</summary>
    public bool IncludeLeft { get; set; }
}

// ---------- Loans & advances ----------

public record LoanRecoveryDto(Guid PayRunId, string PayRunNumber, DateOnly PeriodStart, DateOnly PeriodEnd, PayRunStatus RunStatus, decimal Amount);

/// <summary>
/// Recovered counts finalised pay runs only. PendingRecovery is what draft pay runs plan to take.
/// Recoveries (every pay run that takes from this loan) is filled on GET by id only.
/// </summary>
public record EmployeeLoanDto(
    Guid Id,
    string Number,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    EmployeeLoanType Type,
    DateOnly LoanDate,
    decimal Amount,
    decimal InstalmentAmount,
    decimal Recovered,
    decimal Outstanding,
    decimal PendingRecovery,
    EmployeeLoanStatus Status,
    PaymentMethod Method,
    string? Reference,
    string? Note,
    DateOnly? CancelledOn,
    string? CancelReason,
    string? CreatedBy,
    DateTime CreatedAt,
    IReadOnlyList<LoanRecoveryDto> Recoveries);

/// <summary>LoanDate defaults to today. InstalmentAmount defaults to the full amount (recover in one go), the usual for an advance.</summary>
public record CreateEmployeeLoanRequest(
    Guid EmployeeId,
    EmployeeLoanType Type,
    DateOnly? LoanDate,
    decimal Amount,
    decimal? InstalmentAmount,
    PaymentMethod Method,
    string? Reference,
    string? Note);

/// <summary>Changes the default deduction for pay runs created from now on.</summary>
public record UpdateLoanInstalmentRequest(decimal InstalmentAmount);

public record CancelEmployeeLoanRequest(string Reason);

public class EmployeeLoanQuery : PagedQuery
{
    public Guid? EmployeeId { get; set; }
    public EmployeeLoanStatus? Status { get; set; }
    public EmployeeLoanType? Type { get; set; }
}

// ---------- Pay runs & payslips ----------

public record PayslipRecoveryDto(Guid LoanId, string LoanNumber, EmployeeLoanType LoanType, decimal Amount);

public record PayslipDto(
    Guid Id,
    Guid PayRunId,
    string PayRunNumber,
    PayFrequency Frequency,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    PayRunStatus RunStatus,
    Guid EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    string? Designation,
    decimal Salary,
    int DaysInPeriod,
    decimal AbsentDays,
    decimal AbsentDeduction,
    decimal OvertimeHours,
    decimal OvertimeRatePerHour,
    decimal OvertimeAmount,
    decimal Bonus,
    decimal GrossPay,
    decimal LoanRecovery,
    decimal OtherDeductions,
    decimal NetPay,
    string? Note,
    bool IsPaid,
    DateOnly? PaidOn,
    PaymentMethod? PaidMethod,
    string? PaidReference,
    IReadOnlyList<PayslipRecoveryDto> Recoveries);

public record PayRunSummaryDto(
    Guid Id,
    string Number,
    PayFrequency Frequency,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    PayRunStatus Status,
    int EmployeeCount,
    decimal TotalGross,
    decimal TotalLoanRecovery,
    decimal TotalOtherDeductions,
    decimal TotalNet,
    int PaidCount,
    decimal PaidAmount,
    DateTime CreatedAt);

public record PayRunDto(
    PayRunSummaryDto Summary,
    string? Note,
    DateTime? FinalisedAt,
    string? FinalisedBy,
    string? CreatedBy,
    IReadOnlyList<PayslipDto> Payslips);

/// <summary>
/// Monthly: any date in the month (the run covers the whole month). Weekly: the first day of the week (covers 7 days).
/// Adds a payslip for every employee on that frequency who worked in the period, with days before joining /
/// after leaving pre-filled as absent and loan instalments pre-filled as recoveries.
/// </summary>
public record CreatePayRunRequest(PayFrequency Frequency, DateOnly PeriodStart, string? Note);

public record PayslipRecoveryLine(Guid LoanId, decimal Amount);

/// <summary>Draft runs only. Recoveries: the full list for this payslip (omit to keep as is; empty list = recover nothing).</summary>
public record UpdatePayslipRequest(
    decimal AbsentDays,
    decimal OvertimeHours,
    decimal Bonus,
    decimal OtherDeductions,
    string? Note,
    IReadOnlyList<PayslipRecoveryLine>? Recoveries);

/// <summary>PaidOn defaults to today.</summary>
public record MarkPayslipPaidRequest(DateOnly? PaidOn, PaymentMethod Method, string? Reference);

public class PayRunQuery : PagedQuery
{
    public PayFrequency? Frequency { get; set; }
    public PayRunStatus? Status { get; set; }
    /// <summary>Runs whose period starts in this year.</summary>
    public int? Year { get; set; }
}

public class PayslipQuery : PagedQuery
{
    public Guid? EmployeeId { get; set; }
    public PayRunStatus? RunStatus { get; set; }
    public bool? IsPaid { get; set; }
}

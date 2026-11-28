namespace ClearwaterERP.Api.Entities;

public enum PayFrequency
{
    Monthly,
    Weekly,
}

/// <summary>Someone on the payroll. Salary is per pay period (per month or per week, by PayFrequency).</summary>
public class Employee : TenantEntity
{
    /// <summary>Unique per company. Generated (E-00001) when not given.</summary>
    public required string Code { get; set; }
    public required string Name { get; set; }
    /// <summary>National ID (CNIC) or similar.</summary>
    public string? NationalId { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Designation { get; set; }
    public string? Department { get; set; }

    public DateOnly JoinDate { get; set; }
    /// <summary>Last working day. Not included in pay runs for periods starting after this.</summary>
    public DateOnly? LeftOn { get; set; }

    public PayFrequency PayFrequency { get; set; }
    /// <summary>Salary for one full period: per month for monthly staff, per week for weekly staff.</summary>
    public decimal Salary { get; set; }
    /// <summary>Paid for each overtime hour. 0 = no overtime pay.</summary>
    public decimal OvertimeRatePerHour { get; set; }

    /// <summary>Where salary is usually paid, e.g. "HBL 1234-5678". Free text.</summary>
    public string? BankAccount { get; set; }
    public string? Notes { get; set; }
}

public enum EmployeeLoanType
{
    /// <summary>Salary advance, usually recovered in one go from the next pay.</summary>
    Advance,
    /// <summary>Recovered in instalments over several pay periods.</summary>
    Loan,
}

public enum EmployeeLoanStatus
{
    /// <summary>Something still to recover.</summary>
    Active,
    /// <summary>Fully recovered.</summary>
    Settled,
    /// <summary>Entered by mistake (only possible before anything was recovered).</summary>
    Cancelled,
}

/// <summary>
/// Money given to an employee and recovered from their pay. Recovered goes up when a pay run is
/// finalised (from its payslips' recovery lines) and back down if that run is reopened.
/// </summary>
public class EmployeeLoan : TenantEntity
{
    /// <summary>LOAN-00001.</summary>
    public required string Number { get; set; }
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    public EmployeeLoanType Type { get; set; }
    public DateOnly LoanDate { get; set; }
    public decimal Amount { get; set; }
    /// <summary>Taken from each pay by default (the last instalment is whatever is left).</summary>
    public decimal InstalmentAmount { get; set; }
    /// <summary>Total recovered through finalised pay runs.</summary>
    public decimal Recovered { get; set; }
    public EmployeeLoanStatus Status { get; set; } = EmployeeLoanStatus.Active;

    /// <summary>How the money was handed over.</summary>
    public PaymentMethod Method { get; set; }
    public string? Reference { get; set; }
    public string? Note { get; set; }

    public DateOnly? CancelledOn { get; set; }
    public string? CancelReason { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

public enum PayRunStatus
{
    /// <summary>Payslips can be edited (absent days, overtime, recoveries...).</summary>
    Draft,
    /// <summary>Locked. Loan recoveries are counted. Payslips can be marked paid.</summary>
    Finalised,
}

/// <summary>Salary sheet for one period and one pay frequency, e.g. "Monthly, November 2026" or "Weekly, 23–29 Nov".</summary>
public class PayRun : TenantEntity
{
    /// <summary>SAL-00001.</summary>
    public required string Number { get; set; }
    public PayFrequency Frequency { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public PayRunStatus Status { get; set; } = PayRunStatus.Draft;
    public string? Note { get; set; }

    public DateTime? FinalisedAt { get; set; }
    public Guid? FinalisedByUserId { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public List<Payslip> Payslips { get; set; } = [];
}

/// <summary>
/// One employee's pay for one pay run. Salary and rates are copied from the employee when the run is
/// created, so later changes to the employee don't rewrite history.
///   Gross = Salary − AbsentDeduction + OvertimeAmount + Bonus
///   Net   = Gross − LoanRecovery − OtherDeductions
/// AbsentDeduction = Salary ÷ DaysInPeriod × AbsentDays (calendar days: days in the month, or 7).
/// </summary>
public class Payslip : TenantEntity
{
    public Guid PayRunId { get; set; }
    public PayRun PayRun { get; set; } = null!;
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;

    public required string EmployeeCode { get; set; }
    public required string EmployeeName { get; set; }
    public string? Designation { get; set; }

    public decimal Salary { get; set; }
    public int DaysInPeriod { get; set; }
    public decimal AbsentDays { get; set; }
    public decimal AbsentDeduction { get; set; }

    public decimal OvertimeHours { get; set; }
    public decimal OvertimeRatePerHour { get; set; }
    public decimal OvertimeAmount { get; set; }

    public decimal Bonus { get; set; }
    public decimal GrossPay { get; set; }

    public decimal LoanRecovery { get; set; }
    public decimal OtherDeductions { get; set; }
    public decimal NetPay { get; set; }
    public string? Note { get; set; }

    public DateOnly? PaidOn { get; set; }
    public PaymentMethod? PaidMethod { get; set; }
    public string? PaidReference { get; set; }

    public List<PayslipLoanRecovery> Recoveries { get; set; } = [];
}

/// <summary>How much of one loan a payslip recovers. Counted against the loan when the run is finalised.</summary>
public class PayslipLoanRecovery : TenantEntity
{
    public Guid PayslipId { get; set; }
    public Payslip Payslip { get; set; } = null!;
    public Guid LoanId { get; set; }
    public EmployeeLoan Loan { get; set; } = null!;
    public decimal Amount { get; set; }
}

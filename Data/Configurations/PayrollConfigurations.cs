using ClearwaterERP.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClearwaterERP.Api.Data.Configurations;

public class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.Property(e => e.Code).HasMaxLength(30);
        builder.Property(e => e.Name).HasMaxLength(200);
        builder.Property(e => e.NationalId).HasMaxLength(30);
        builder.Property(e => e.Phone).HasMaxLength(30);
        builder.Property(e => e.Address).HasMaxLength(500);
        builder.Property(e => e.Designation).HasMaxLength(100);
        builder.Property(e => e.Department).HasMaxLength(100);
        builder.Property(e => e.PayFrequency).HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Salary).AsMoney();
        builder.Property(e => e.OvertimeRatePerHour).AsMoney();
        builder.Property(e => e.BankAccount).HasMaxLength(100);
        builder.Property(e => e.Notes).HasMaxLength(2000);

        builder.HasIndex(e => new { e.TenantId, e.Code }).IsUnique();
        builder.HasIndex(e => new { e.TenantId, e.Name });

        builder.ToTable(t => t.HasCheckConstraint("ck_employees_amounts", "salary >= 0 AND overtime_rate_per_hour >= 0"));
    }
}

public class EmployeeLoanConfiguration : IEntityTypeConfiguration<EmployeeLoan>
{
    public void Configure(EntityTypeBuilder<EmployeeLoan> builder)
    {
        builder.Property(l => l.Number).HasMaxLength(30);
        builder.Property(l => l.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Method).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Amount).AsMoney();
        builder.Property(l => l.InstalmentAmount).AsMoney();
        builder.Property(l => l.Recovered).AsMoney();
        builder.Property(l => l.Reference).HasMaxLength(100);
        builder.Property(l => l.Note).HasMaxLength(500);
        builder.Property(l => l.CancelReason).HasMaxLength(500);

        builder.HasIndex(l => new { l.TenantId, l.Number }).IsUnique();
        builder.HasIndex(l => new { l.TenantId, l.EmployeeId, l.Status });

        builder.ToTable(t => t.HasCheckConstraint("ck_employee_loans_amounts",
            "amount > 0 AND instalment_amount > 0 AND recovered >= 0 AND recovered <= amount"));

        builder.HasOne(l => l.Employee).WithMany().HasForeignKey(l => l.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PayRunConfiguration : IEntityTypeConfiguration<PayRun>
{
    public void Configure(EntityTypeBuilder<PayRun> builder)
    {
        builder.Property(r => r.Number).HasMaxLength(30);
        builder.Property(r => r.Frequency).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Note).HasMaxLength(500);

        builder.HasIndex(r => new { r.TenantId, r.Number }).IsUnique();
        // One run per frequency and period start; overlapping weekly periods are checked in PayRunService.
        builder.HasIndex(r => new { r.TenantId, r.Frequency, r.PeriodStart }).IsUnique();

        builder.ToTable(t => t.HasCheckConstraint("ck_pay_runs_period", "period_end >= period_start"));
    }
}

public class PayslipConfiguration : IEntityTypeConfiguration<Payslip>
{
    public void Configure(EntityTypeBuilder<Payslip> builder)
    {
        builder.Property(p => p.EmployeeCode).HasMaxLength(30);
        builder.Property(p => p.EmployeeName).HasMaxLength(200);
        builder.Property(p => p.Designation).HasMaxLength(100);
        builder.Property(p => p.Salary).AsMoney();
        builder.Property(p => p.AbsentDays).HasPrecision(5, 1);
        builder.Property(p => p.AbsentDeduction).AsMoney();
        builder.Property(p => p.OvertimeHours).HasPrecision(7, 2);
        builder.Property(p => p.OvertimeRatePerHour).AsMoney();
        builder.Property(p => p.OvertimeAmount).AsMoney();
        builder.Property(p => p.Bonus).AsMoney();
        builder.Property(p => p.GrossPay).AsMoney();
        builder.Property(p => p.LoanRecovery).AsMoney();
        builder.Property(p => p.OtherDeductions).AsMoney();
        builder.Property(p => p.NetPay).AsMoney();
        builder.Property(p => p.Note).HasMaxLength(500);
        builder.Property(p => p.PaidMethod).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.PaidReference).HasMaxLength(100);

        builder.HasIndex(p => new { p.TenantId, p.PayRunId, p.EmployeeId }).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.EmployeeId });

        builder.ToTable(t => t.HasCheckConstraint("ck_payslips_net_not_negative", "net_pay >= 0"));

        builder.HasOne(p => p.PayRun).WithMany(r => r.Payslips).HasForeignKey(p => p.PayRunId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(p => p.Employee).WithMany().HasForeignKey(p => p.EmployeeId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PayslipLoanRecoveryConfiguration : IEntityTypeConfiguration<PayslipLoanRecovery>
{
    public void Configure(EntityTypeBuilder<PayslipLoanRecovery> builder)
    {
        builder.Property(r => r.Amount).AsMoney();

        builder.HasIndex(r => new { r.TenantId, r.PayslipId, r.LoanId }).IsUnique();
        builder.HasIndex(r => new { r.TenantId, r.LoanId });

        builder.ToTable(t => t.HasCheckConstraint("ck_payslip_loan_recoveries_amount_positive", "amount > 0"));

        builder.HasOne(r => r.Payslip).WithMany(p => p.Recoveries).HasForeignKey(r => r.PayslipId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(r => r.Loan).WithMany().HasForeignKey(r => r.LoanId).OnDelete(DeleteBehavior.Restrict);
    }
}

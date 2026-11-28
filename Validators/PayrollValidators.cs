using ClearwaterERP.Api.DTOs;
using FluentValidation;

namespace ClearwaterERP.Api.Validators;

public class SaveEmployeeRequestValidator : AbstractValidator<SaveEmployeeRequest>
{
    public SaveEmployeeRequestValidator()
    {
        RuleFor(x => x.Code).MaximumLength(30)
            .Matches("^[A-Za-z0-9_-]*$").WithMessage("Code may only contain letters, numbers, '-' and '_'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NationalId).MaximumLength(30);
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.Designation).MaximumLength(100);
        RuleFor(x => x.Department).MaximumLength(100);
        RuleFor(x => x.LeftOn).GreaterThanOrEqualTo(x => x.JoinDate).When(x => x.LeftOn is not null)
            .WithMessage("Leaving date can't be before the joining date.");
        RuleFor(x => x.PayFrequency).IsInEnum();
        RuleFor(x => x.Salary).GreaterThanOrEqualTo(0).Money();
        RuleFor(x => x.OvertimeRatePerHour).GreaterThanOrEqualTo(0).Money();
        RuleFor(x => x.BankAccount).MaximumLength(100);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public class CreateEmployeeLoanRequestValidator : AbstractValidator<CreateEmployeeLoanRequest>
{
    public CreateEmployeeLoanRequestValidator()
    {
        RuleFor(x => x.EmployeeId).NotEmpty();
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.LoanDate).NotInFuture();
        RuleFor(x => x.Amount).GreaterThan(0).Money();
        RuleFor(x => x.InstalmentAmount!.Value).GreaterThan(0).Money()
            .LessThanOrEqualTo(x => x.Amount).WithMessage("Instalment can't be more than the amount.")
            .When(x => x.InstalmentAmount is not null).OverridePropertyName(nameof(CreateEmployeeLoanRequest.InstalmentAmount));
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.Reference).MaximumLength(100);
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class UpdateLoanInstalmentRequestValidator : AbstractValidator<UpdateLoanInstalmentRequest>
{
    public UpdateLoanInstalmentRequestValidator()
    {
        RuleFor(x => x.InstalmentAmount).GreaterThan(0).Money();
    }
}

public class CancelEmployeeLoanRequestValidator : AbstractValidator<CancelEmployeeLoanRequest>
{
    public CancelEmployeeLoanRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public class CreatePayRunRequestValidator : AbstractValidator<CreatePayRunRequest>
{
    public CreatePayRunRequestValidator()
    {
        RuleFor(x => x.Frequency).IsInEnum();
        RuleFor(x => x.PeriodStart)
            .Must(d => d <= DateOnly.FromDateTime(DateTime.UtcNow).AddDays(31))
            .WithMessage("Pay period can't start more than a month from now.");
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class UpdatePayslipRequestValidator : AbstractValidator<UpdatePayslipRequest>
{
    public UpdatePayslipRequestValidator()
    {
        RuleFor(x => x.AbsentDays).GreaterThanOrEqualTo(0).PrecisionScale(5, 1, true)
            .WithMessage("Absent days must be zero or more, with at most one decimal (e.g. 1.5).");
        RuleFor(x => x.OvertimeHours).InclusiveBetween(0, 1000).PrecisionScale(7, 2, true);
        RuleFor(x => x.Bonus).GreaterThanOrEqualTo(0).Money();
        RuleFor(x => x.OtherDeductions).GreaterThanOrEqualTo(0).Money();
        RuleFor(x => x.Note).MaximumLength(500);
        RuleForEach(x => x.Recoveries).ChildRules(line =>
        {
            line.RuleFor(l => l.LoanId).NotEmpty();
            line.RuleFor(l => l.Amount).GreaterThanOrEqualTo(0).Money();
        });
        RuleFor(x => x.Recoveries)
            .Must(r => r is null || r.Select(l => l.LoanId).Distinct().Count() == r.Count)
            .WithMessage("Each loan can appear only once.");
    }
}

public class MarkPayslipPaidRequestValidator : AbstractValidator<MarkPayslipPaidRequest>
{
    public MarkPayslipPaidRequestValidator()
    {
        RuleFor(x => x.PaidOn).NotInFuture();
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.Reference).MaximumLength(100);
    }
}

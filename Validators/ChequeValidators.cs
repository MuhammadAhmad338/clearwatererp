using ClearwaterERP.Api.DTOs;
using FluentValidation;

namespace ClearwaterERP.Api.Validators;

internal static class ChequeRules
{
    /// <summary>A cheque is valid for about six months; a year either side catches typos without getting in the way.</summary>
    public static IRuleBuilderOptions<T, DateOnly> ReasonableChequeDate<T>(this IRuleBuilder<T, DateOnly> rule) =>
        rule.Must(d =>
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                return d >= today.AddYears(-1) && d <= today.AddYears(1);
            })
            .WithMessage("Cheque date must be within a year of today.");
}

public class CreateChequeRequestValidator : AbstractValidator<CreateChequeRequest>
{
    public CreateChequeRequestValidator()
    {
        RuleFor(x => x.Direction).IsInEnum();
        RuleFor(x => x.PartyId).NotEmpty();
        RuleFor(x => x.ChequeNumber).NotEmpty().MaximumLength(30);
        RuleFor(x => x.BankName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.BranchName).MaximumLength(100);
        RuleFor(x => x.ChequeDate).ReasonableChequeDate();
        RuleFor(x => x.IssueDate).NotInFuture();
        RuleFor(x => x.Amount).GreaterThan(0).Money();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class UpdateChequeRequestValidator : AbstractValidator<UpdateChequeRequest>
{
    public UpdateChequeRequestValidator()
    {
        RuleFor(x => x.PartyId).NotEmpty();
        RuleFor(x => x.ChequeNumber).NotEmpty().MaximumLength(30);
        RuleFor(x => x.BankName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.BranchName).MaximumLength(100);
        RuleFor(x => x.ChequeDate).ReasonableChequeDate();
        RuleFor(x => (DateOnly?)x.IssueDate).NotInFuture().OverridePropertyName(nameof(UpdateChequeRequest.IssueDate));
        RuleFor(x => x.Amount).GreaterThan(0).Money();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class DepositChequeRequestValidator : AbstractValidator<DepositChequeRequest>
{
    public DepositChequeRequestValidator()
    {
        RuleFor(x => x.Date).NotInFuture();
        RuleFor(x => x.DepositAccount).MaximumLength(150);
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class ClearChequeRequestValidator : AbstractValidator<ClearChequeRequest>
{
    public ClearChequeRequestValidator()
    {
        RuleFor(x => x.Date).NotInFuture();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class BounceChequeRequestValidator : AbstractValidator<BounceChequeRequest>
{
    public BounceChequeRequestValidator()
    {
        RuleFor(x => x.Date).NotInFuture();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public class CancelChequeRequestValidator : AbstractValidator<CancelChequeRequest>
{
    public CancelChequeRequestValidator()
    {
        RuleFor(x => x.Date).NotInFuture();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

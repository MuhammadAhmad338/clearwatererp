using ClearwaterERP.Api.DTOs;
using FluentValidation;

namespace ClearwaterERP.Api.Validators;

internal static class DateRules
{
    /// <summary>Business dates can be back-dated but not set in the future (one day of slack covers time zones).</summary>
    public static IRuleBuilderOptions<T, DateOnly?> NotInFuture<T>(this IRuleBuilder<T, DateOnly?> rule) =>
        rule.Must(d => d is null || d <= DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))
            .WithMessage("Date cannot be in the future.");

    public static IRuleBuilderOptions<T, decimal> Money<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.PrecisionScale(18, 2, true);
}

public class PartyDetailsValidator : AbstractValidator<IPartyDetails>
{
    public PartyDetailsValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ContactPerson).MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(30);
        RuleFor(x => x.Email).MaximumLength(256).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.TaxNumber).MaximumLength(50);
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
        RuleFor(x => x.PaymentTermsDays).InclusiveBetween(0, 365);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public class CreatePartyRequestValidator : AbstractValidator<CreatePartyRequest>
{
    public CreatePartyRequestValidator()
    {
        Include(new PartyDetailsValidator());
        RuleFor(x => x.Code).MaximumLength(30)
            .Matches("^[A-Za-z0-9_-]*$").WithMessage("Code may only contain letters, numbers, '-' and '_'.");
        RuleFor(x => x.OpeningBalance).Money();
        RuleFor(x => x.OpeningBalanceDate).NotInFuture();
    }
}

public class UpdatePartyRequestValidator : AbstractValidator<UpdatePartyRequest>
{
    public UpdatePartyRequestValidator()
    {
        Include(new PartyDetailsValidator());
        RuleFor(x => x.Code).NotEmpty().MaximumLength(30)
            .Matches("^[A-Za-z0-9_-]+$").WithMessage("Code may only contain letters, numbers, '-' and '_'.");
    }
}

public class BalanceAdjustmentRequestValidator : AbstractValidator<BalanceAdjustmentRequest>
{
    public BalanceAdjustmentRequestValidator()
    {
        RuleFor(x => x.Amount).NotEqual(0).Money();
        RuleFor(x => x.EntryDate).NotInFuture();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public class RecordPaymentRequestValidator : AbstractValidator<RecordPaymentRequest>
{
    public RecordPaymentRequestValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0).Money();
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.PaymentDate).NotInFuture();
        RuleFor(x => x.Reference).MaximumLength(100);
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class VoidPaymentRequestValidator : AbstractValidator<VoidPaymentRequest>
{
    public VoidPaymentRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

using ClearwaterERP.Api.DTOs;
using FluentValidation;

namespace ClearwaterERP.Api.Validators;

public class AdminLoginRequestValidator : AbstractValidator<AdminLoginRequest>
{
    public AdminLoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public class CreateTenantRequestValidator : AbstractValidator<CreateTenantRequest>
{
    public CreateTenantRequestValidator()
    {
        RuleFor(x => x.CompanyName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.OwnerFullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.OwnerEmail).ValidEmail();
        RuleFor(x => x.TemporaryPassword!).StrongPassword().When(x => !string.IsNullOrEmpty(x.TemporaryPassword));
        RuleFor(x => x.Plan).IsInEnum();
        RuleFor(x => x.PaidUntil).NotEmpty();
        RuleFor(x => x.AdminNotes).MaximumLength(2000);
    }
}

public class UpdateSubscriptionRequestValidator : AbstractValidator<UpdateSubscriptionRequest>
{
    public UpdateSubscriptionRequestValidator()
    {
        RuleFor(x => x.Plan).IsInEnum();
        RuleFor(x => x.PaidUntil).NotEmpty();
        RuleFor(x => x.AdminNotes).MaximumLength(2000);
    }
}

public class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.TemporaryPassword!).StrongPassword().When(x => !string.IsNullOrEmpty(x.TemporaryPassword));
    }
}

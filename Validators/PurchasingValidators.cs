using ClearwaterERP.Api.DTOs;
using FluentValidation;

namespace ClearwaterERP.Api.Validators;

public class PurchaseLineRequestValidator : AbstractValidator<PurchaseLineRequest>
{
    public PurchaseLineRequestValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
        RuleFor(x => x.UnitCost).GreaterThanOrEqualTo(0).PrecisionScale(18, 4, true);
        RuleFor(x => x.DiscountPercent).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
        RuleFor(x => x.TaxPercent).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
    }
}

public class SavePurchaseOrderRequestValidator : AbstractValidator<SavePurchaseOrderRequest>
{
    public SavePurchaseOrderRequestValidator()
    {
        RuleFor(x => x.SupplierId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.OrderDate).NotInFuture();
        RuleFor(x => x.ExpectedDate).Must((x, d) => d is null || x.OrderDate is null || d >= x.OrderDate)
            .WithMessage("Expected date can't be before the order date.");
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 500).WithMessage("At most 500 lines.");
        RuleForEach(x => x.Lines).SetValidator(new PurchaseLineRequestValidator());
    }
}

public class SavePurchaseBillRequestValidator : AbstractValidator<SavePurchaseBillRequest>
{
    public SavePurchaseBillRequestValidator()
    {
        RuleFor(x => x.SupplierId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.BillDate).NotInFuture();
        RuleFor(x => x.DueDate).Must((x, d) => d is null || x.BillDate is null || d >= x.BillDate)
            .WithMessage("Due date can't be before the bill date.");
        RuleFor(x => x.SupplierInvoiceNumber).MaximumLength(50);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 500).WithMessage("At most 500 lines.");
        RuleForEach(x => x.Lines).SetValidator(new PurchaseLineRequestValidator());
    }
}

public class VoidPurchaseBillRequestValidator : AbstractValidator<VoidPurchaseBillRequest>
{
    public VoidPurchaseBillRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public class CreatePurchaseReturnRequestValidator : AbstractValidator<CreatePurchaseReturnRequest>
{
    public CreatePurchaseReturnRequestValidator()
    {
        RuleFor(x => x.PurchaseBillId).NotEmpty();
        RuleFor(x => x.ReturnDate).NotInFuture();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 500).WithMessage("At most 500 lines.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.PurchaseBillLineId).NotEmpty();
            line.RuleFor(l => l.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
        });
    }
}

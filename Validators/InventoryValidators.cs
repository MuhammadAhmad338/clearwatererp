using ClearwaterERP.Api.DTOs;
using FluentValidation;

namespace ClearwaterERP.Api.Validators;

public class SaveCategoryRequestValidator : AbstractValidator<SaveCategoryRequest>
{
    public SaveCategoryRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Description).MaximumLength(500);
    }
}

public class SaveUnitRequestValidator : AbstractValidator<SaveUnitRequest>
{
    public SaveUnitRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Symbol).NotEmpty().MaximumLength(10);
    }
}

public class SaveWarehouseRequestValidator : AbstractValidator<SaveWarehouseRequest>
{
    public SaveWarehouseRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20)
            .Matches("^[A-Za-z0-9_-]+$").WithMessage("Code may only contain letters, numbers, '-' and '_'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.IsActive).Equal(true).When(x => x.IsDefault)
            .WithMessage("The default warehouse must be active.");
    }
}

public class SaveProductRequestValidator : AbstractValidator<SaveProductRequest>
{
    public SaveProductRequestValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().MaximumLength(50)
            .Matches(@"^\S+$").WithMessage("SKU cannot contain spaces.");
        RuleFor(x => x.Barcode).MaximumLength(50);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.UnitId).NotEmpty();
        RuleFor(x => x.CostPrice).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
        RuleFor(x => x.SalePrice).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
        RuleFor(x => x.ReorderLevel).GreaterThanOrEqualTo(0).PrecisionScale(18, 3, true);
    }
}

public class StockAdjustmentRequestValidator : AbstractValidator<StockAdjustmentRequest>
{
    public StockAdjustmentRequestValidator()
    {
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 500).WithMessage("At most 500 lines per document.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.ProductId).NotEmpty();
            line.RuleFor(l => l.Quantity).NotEqual(0).PrecisionScale(18, 3, true);
            line.RuleFor(l => l.UnitCost).GreaterThanOrEqualTo(0);
        });
        RuleForEach(x => x.Lines)
            .Must(l => l.Quantity > 0).When(x => x.IsOpeningStock)
            .WithMessage("Opening stock quantities must be positive.");
    }
}

public class StockTransferRequestValidator : AbstractValidator<StockTransferRequest>
{
    public StockTransferRequestValidator()
    {
        RuleFor(x => x.FromWarehouseId).NotEmpty();
        RuleFor(x => x.ToWarehouseId).NotEmpty()
            .NotEqual(x => x.FromWarehouseId).WithMessage("Source and destination warehouses must be different.");
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 500).WithMessage("At most 500 lines per document.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.ProductId).NotEmpty();
            line.RuleFor(l => l.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
        });
    }
}

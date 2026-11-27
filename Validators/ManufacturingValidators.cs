using ClearwaterERP.Api.DTOs;
using FluentValidation;

namespace ClearwaterERP.Api.Validators;

public class SaveBomRequestValidator : AbstractValidator<SaveBomRequest>
{
    public SaveBomRequestValidator()
    {
        RuleFor(x => x.Code).MaximumLength(30);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.OutputQuantity).GreaterThan(0).PrecisionScale(18, 3, true);
        RuleFor(x => x.LabourCostPerUnit).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
        RuleFor(x => x.OverheadCostPerUnit).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, true);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 200).WithMessage("At most 200 components.");
        RuleFor(x => x.Lines).Must(l => l.Select(c => c.ComponentId).Distinct().Count() == l.Count)
            .WithMessage("Each component can appear only once; add the quantities together.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.ComponentId).NotEmpty();
            line.RuleFor(l => l.Quantity).GreaterThan(0).PrecisionScale(18, 4, true);
            line.RuleFor(l => l.WastagePercent).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
            line.RuleFor(l => l.Notes).MaximumLength(500);
        });
        RuleForEach(x => x.Lines).Must((x, l) => l.ComponentId != x.ProductId)
            .WithMessage("A product can't be a component of itself.");
    }
}

public class SaveProductionOrderRequestValidator : AbstractValidator<SaveProductionOrderRequest>
{
    public SaveProductionOrderRequestValidator()
    {
        RuleFor(x => x).Must(x => x.BillOfMaterialsId is not null || x.ProductId is not null)
            .WithMessage("Give billOfMaterialsId, or productId to use that product's default BOM.");
        RuleFor(x => x.PlannedQuantity).GreaterThan(0).PrecisionScale(18, 3, true);
        RuleFor(x => x.RawMaterialWarehouseId).NotEmpty();
        RuleFor(x => x.WipWarehouseId).NotEmpty()
            .NotEqual(x => x.RawMaterialWarehouseId).WithMessage("The WIP (factory floor) warehouse must differ from the raw material store.")
            .NotEqual(x => x.FinishedGoodsWarehouseId).WithMessage("The WIP (factory floor) warehouse must differ from the finished goods godown.");
        RuleFor(x => x.FinishedGoodsWarehouseId).NotEmpty();
        RuleFor(x => x.DueDate).Must((x, d) => d is null || x.StartDate is null || d >= x.StartDate)
            .WithMessage("Due date can't be before the start date.");
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public class ProductionMaterialLineValidator : AbstractValidator<ProductionMaterialLine>
{
    public ProductionMaterialLineValidator()
    {
        RuleFor(x => x.ProductionOrderLineId).NotEmpty();
        RuleFor(x => x.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
    }
}

public class IssueMaterialRequestValidator : AbstractValidator<IssueMaterialRequest>
{
    public IssueMaterialRequestValidator()
    {
        RuleFor(x => x.EntryDate).NotInFuture();
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Lines!).NotEmpty().When(x => x.Lines is not null).WithMessage("Omit lines to issue everything still needed.");
        RuleForEach(x => x.Lines).SetValidator(new ProductionMaterialLineValidator());
    }
}

public class ReturnMaterialRequestValidator : AbstractValidator<ReturnMaterialRequest>
{
    public ReturnMaterialRequestValidator()
    {
        RuleFor(x => x.EntryDate).NotInFuture();
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).SetValidator(new ProductionMaterialLineValidator());
    }
}

public class RecordOutputRequestValidator : AbstractValidator<RecordOutputRequest>
{
    public RecordOutputRequestValidator()
    {
        RuleFor(x => x.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
        RuleFor(x => x.EntryDate).NotInFuture();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class CompleteProductionRequestValidator : AbstractValidator<CompleteProductionRequest>
{
    public CompleteProductionRequestValidator()
    {
        RuleFor(x => x.EntryDate).NotInFuture();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

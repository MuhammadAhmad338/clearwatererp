using ClearwaterERP.Api.DTOs;
using FluentValidation;

namespace ClearwaterERP.Api.Validators;

public class SalesLineRequestValidator : AbstractValidator<SalesLineRequest>
{
    public SalesLineRequestValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
        RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0).PrecisionScale(18, 4, true);
        RuleFor(x => x.DiscountPercent).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
        RuleFor(x => x.TaxPercent).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
        RuleFor(x => x).Must(x => x.SalesOrderLineId is null || x.DeliveryChallanLineId is null)
            .WithMessage("Set salesOrderLineId or deliveryChallanLineId, not both. A challan line already knows its order line.");
    }
}

public class SaveSalesOrderRequestValidator : AbstractValidator<SaveSalesOrderRequest>
{
    public SaveSalesOrderRequestValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.OrderDate).NotInFuture();
        RuleFor(x => x.DeliveryDate).Must((x, d) => d is null || x.OrderDate is null || d >= x.OrderDate)
            .WithMessage("Delivery date can't be before the order date.");
        RuleFor(x => x.CustomerReference).MaximumLength(100);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.WithholdingTaxPercent).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
        RuleFor(x => x.RetentionPercent).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 500).WithMessage("At most 500 lines.");
        RuleForEach(x => x.Lines).SetValidator(new SalesLineRequestValidator());
        RuleForEach(x => x.Lines).Must(l => l.SalesOrderLineId is null && l.DeliveryChallanLineId is null)
            .WithMessage("Order lines can't refer to other order or challan lines.");
    }
}

public class SaveDeliveryChallanRequestValidator : AbstractValidator<SaveDeliveryChallanRequest>
{
    public SaveDeliveryChallanRequestValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.ChallanDate).NotInFuture();
        RuleFor(x => x.VehicleNumber).MaximumLength(30);
        RuleFor(x => x.DriverName).MaximumLength(100);
        RuleFor(x => x.DeliveryAddress).MaximumLength(500);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 500).WithMessage("At most 500 lines.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.ProductId).NotEmpty();
            line.RuleFor(l => l.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
        });
    }
}

public class SaveSalesInvoiceRequestValidator : AbstractValidator<SaveSalesInvoiceRequest>
{
    public SaveSalesInvoiceRequestValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.WarehouseId).NotEmpty();
        RuleFor(x => x.InvoiceDate).NotInFuture();
        RuleFor(x => x.DueDate).Must((x, d) => d is null || x.InvoiceDate is null || d >= x.InvoiceDate)
            .WithMessage("Due date can't be before the invoice date.");
        RuleFor(x => x.RetentionDueDate).Must((x, d) => d is null || x.InvoiceDate is null || d >= x.InvoiceDate)
            .WithMessage("Retention due date can't be before the invoice date.");
        RuleFor(x => x.RetentionDueDate).Null().When(x => x.RetentionPercent == 0)
            .WithMessage("retentionDueDate only applies when retentionPercent is set.");
        RuleFor(x => x.CustomerReference).MaximumLength(100);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.WithholdingTaxPercent).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
        RuleFor(x => x.RetentionPercent).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
        RuleFor(x => x).Must(x => x.WithholdingTaxPercent + x.RetentionPercent <= 100)
            .WithMessage("Withholding tax and retention together can't be more than 100%.");
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 500).WithMessage("At most 500 lines.");
        RuleForEach(x => x.Lines).SetValidator(new SalesLineRequestValidator());
    }
}

public class VoidSalesDocumentRequestValidator : AbstractValidator<VoidSalesDocumentRequest>
{
    public VoidSalesDocumentRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public class CreateSalesReturnRequestValidator : AbstractValidator<CreateSalesReturnRequest>
{
    public CreateSalesReturnRequestValidator()
    {
        RuleFor(x => x.SalesInvoiceId).NotEmpty();
        RuleFor(x => x.ReturnDate).NotInFuture();
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().Must(l => l.Count <= 500).WithMessage("At most 500 lines.");
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.SalesInvoiceLineId).NotEmpty();
            line.RuleFor(l => l.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
        });
    }
}

using FluentValidation;
using Pos.InventoryService.Domain.Constants;

namespace Pos.InventoryService.Application.Features.StockAdjustments.Commands.QuickAdjustment
{
    public class QuickStockAdjustmentCommandValidator : AbstractValidator<QuickStockAdjustmentCommand>
    {
        public QuickStockAdjustmentCommandValidator()
        {
            RuleFor(x => x.RequestId).NotEmpty();
            RuleFor(x => x.BranchId).NotEmpty();
            RuleFor(x => x.ProductId).NotEmpty();

            RuleFor(x => x.ProductVariantId)
                .Must(id => !id.HasValue || id.Value != Guid.Empty)
                .WithMessage("ProductVariantId must be null or a non-empty GUID.");

            RuleFor(x => x.Kind)
                .Must(kind => QuickAdjustmentKind.All.Contains(kind))
                .WithMessage($"Kind must be one of: {string.Join(", ", QuickAdjustmentKind.All)}.");

            RuleFor(x => x.Reason)
                .Must(reason => QuickAdjustmentReason.All.Contains(reason))
                .WithMessage($"Reason must be one of: {string.Join(", ", QuickAdjustmentReason.All)}.");

            RuleFor(x => x.Quantity).PrecisionScale(18, 3, true);

            RuleFor(x => x.Quantity)
                .GreaterThan(0)
                .When(x => x.Kind != QuickAdjustmentKind.SetCount);

            RuleFor(x => x.Quantity)
                .GreaterThanOrEqualTo(0)
                .When(x => x.Kind == QuickAdjustmentKind.SetCount);

            RuleFor(x => x.RowVersion)
                .NotEmpty()
                .WithMessage("RowVersion is required when setting a count.")
                .When(x => x.Kind == QuickAdjustmentKind.SetCount);

            RuleFor(x => x.Note).MaximumLength(300);

            RuleFor(x => x.Note)
                .NotEmpty()
                .WithMessage("Write a note when the reason is Other.")
                .When(x => x.Reason == QuickAdjustmentReason.Other);
        }
    }
}

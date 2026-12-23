using FluentValidation;

namespace Pos.InventoryService.Application.Features.StockBalances.Queries.GetSummaryQuery
{
    public class GetStockSummaryQueryValidator : AbstractValidator<GetStockSummaryQuery>
    {
        public GetStockSummaryQueryValidator()
        {
            RuleFor(x => x.BranchId)
                .NotEmpty()
                .WithMessage("Branch Id is required.");
        }
    }
}

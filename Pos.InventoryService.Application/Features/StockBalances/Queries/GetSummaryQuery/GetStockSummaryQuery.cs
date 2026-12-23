using MediatR;
using Pos.InventoryService.Application.Features.StockBalances.DTOs;
using Pos.InventoryService.Application.Interfaces.Repositories;
using Pos.InventoryService.Application.Interfaces.Services;

namespace Pos.InventoryService.Application.Features.StockBalances.Queries.GetSummaryQuery
{
    public class GetStockSummaryQuery : IRequest<StockSummaryDto>
    {
        public Guid BranchId { get; set; }
    }

    public class GetStockSummaryQueryHandler : IRequestHandler<GetStockSummaryQuery, StockSummaryDto>
    {
        private readonly IStockBalanceRepositoryAsync _stockBalanceRepository;
        private readonly ICurrentUserService _currentUserService;

        public GetStockSummaryQueryHandler(
            IStockBalanceRepositoryAsync stockBalanceRepository,
            ICurrentUserService currentUserService)
        {
            _stockBalanceRepository = stockBalanceRepository;
            _currentUserService = currentUserService;
        }

        public async Task<StockSummaryDto> Handle(GetStockSummaryQuery request, CancellationToken cancellationToken)
        {
            var tenantId = _currentUserService.TenantId;

            if (!tenantId.HasValue || tenantId.Value == Guid.Empty)
                throw new UnauthorizedAccessException("TenantId claim is missing or invalid.");

            return await _stockBalanceRepository.GetStockSummaryAsync(
                tenantId.Value, request.BranchId, cancellationToken);
        }
    }
}

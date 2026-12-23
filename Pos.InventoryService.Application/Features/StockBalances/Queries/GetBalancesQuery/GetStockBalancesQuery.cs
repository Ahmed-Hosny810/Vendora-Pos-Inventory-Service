using MediatR;
using Pos.InventoryService.Application.Features.StockBalances.DTOs;
using Pos.InventoryService.Application.Interfaces.Repositories;
using Pos.InventoryService.Application.Interfaces.Services;
using Pos.InventoryService.Application.Wrappers;


namespace Pos.InventoryService.Application.Features.StockBalances.Queries.GetBalancesQuery
{
    public class GetStockBalancesQuery:IRequest<PagedResponse<IEnumerable<StockListItemDto>>>
    {
        public GetStockBalancesQueryParameter Parameter { get; set; } = new();
    }
    public class GetStockBalancesQueryHandler : IRequestHandler<GetStockBalancesQuery, PagedResponse<IEnumerable<StockListItemDto>>>
    {
        private readonly IStockBalanceRepositoryAsync _stockBalanceRepository;
        private readonly ICurrentUserService _currentUserService;

        public GetStockBalancesQueryHandler(
            IStockBalanceRepositoryAsync stockBalanceRepository,
            ICurrentUserService currentUserService)
        {
            _stockBalanceRepository = stockBalanceRepository;
            _currentUserService = currentUserService;
        }
        public async Task<PagedResponse<IEnumerable<StockListItemDto>>> Handle(GetStockBalancesQuery request, CancellationToken cancellationToken)
        {
            var tenantId = _currentUserService.TenantId;

            if (!tenantId.HasValue || tenantId.Value == Guid.Empty)
            {
                throw new UnauthorizedAccessException("TenantId claim is missing or invalid.");
            }

            return await _stockBalanceRepository.GetStockBalancesPagedResponseAsync(tenantId.Value, request.Parameter.Filter, 
                request.Parameter.OrderKey, request.Parameter.OrderDescending,request.Parameter.PageNumber, request.Parameter.PageSize, cancellationToken);
        }
    }
}

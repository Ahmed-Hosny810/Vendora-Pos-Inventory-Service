using Microsoft.EntityFrameworkCore;
using Pos.InventoryService.Application.Features.StockBalances.DTOs;
using Pos.InventoryService.Application.Features.StockBalances.Queries.GetBalancesQuery;
using Pos.InventoryService.Application.Interfaces.Repositories;
using Pos.InventoryService.Application.Wrappers;
using Pos.InventoryService.Domain.Models;
using Pos.InventoryService.Infrastructure.Persistence.Contexts;
using Pos.InventoryService.Infrastructure.Persistence.QueryExtensions;
using Pos.InventoryService.Infrastructure.Persistence.ReadModels;


namespace Pos.InventoryService.Infrastructure.Persistence.Repositories
{
    public class StockBalanceRepositoryAsync : GenericRepositoryAsync<StockBalance, Guid>, IStockBalanceRepositoryAsync
    {
        private readonly ApplicationDbContext _context;

        public StockBalanceRepositoryAsync(ApplicationDbContext context) : base(context)
        {
            _context = context;
        }

       
        public async Task<StockBalance?> GetProductStockBalanceAsync(
             Guid tenantId,
             Guid branchId,
             Guid productId,
             Guid? productVariantId,
             CancellationToken cancellationToken)
        {
            return await _context.StockBalances
                .SingleOrDefaultAsync(
                    sb => sb.TenantId == tenantId
                       && sb.BranchId == branchId
                       && sb.ProductId == productId
                       && sb.ProductVariantId == productVariantId,
                    cancellationToken);
        }

        public async Task<IReadOnlyList<StockBalance>> GetBatchStockAvailabilityAsync(Guid tenantId,Guid branchId,List<StockAvailabilityItem> items,
            CancellationToken cancellationToken)
        {
            if (items.Count == 0)
                return Array.Empty<StockBalance>();

            var requestedPairs = items
                .Select(x => (x.ProductId, x.ProductVariantId))
                .ToHashSet();

            var variantIds = items
                .Where(x => x.ProductVariantId.HasValue)
                .Select(x => x.ProductVariantId!.Value)
                .Distinct()
                .ToList();

            var productIds = items
                .Where(x => !x.ProductVariantId.HasValue)
                .Select(x => x.ProductId)
                .Distinct()
                .ToList();

            var balances = await _context.StockBalances              
                .Where(x =>
                    x.TenantId == tenantId &&
                    x.BranchId == branchId &&
                    (
                        (x.ProductVariantId.HasValue &&
                         variantIds.Contains(x.ProductVariantId.Value))
                        ||
                        (!x.ProductVariantId.HasValue &&
                         productIds.Contains(x.ProductId))
                    ))
                .ToListAsync(cancellationToken);

            return balances
                .Where(x => requestedPairs.Contains(
                    (x.ProductId, x.ProductVariantId)))
                .ToList();
        }

        public async Task<PagedResponse<IEnumerable<StockListItemDto>>> GetStockBalancesPagedResponseAsync(Guid tenantId, StockBalanceFilter? filter, StockBalanceOrderKey orderKey, bool orderDescending, int pageNumber, int pageSize, CancellationToken cancellationToken)
        {
            pageNumber = pageNumber <= 0 ? 1 : pageNumber;
            pageSize = pageSize <= 0 ? 10 : pageSize;

            var balances = _context.StockBalances
                .AsNoTracking()
                .ApplyFilters(tenantId, filter);

            var query = WithCatalogNames(balances)
                .ApplySearch(filter?.Search);

            var totalCount = await query
                .CountAsync(cancellationToken);

            var items = await query
               .ApplyOrdering(orderKey, orderDescending)
               .Skip((pageNumber - 1) * pageSize)
               .Take(pageSize)
               .ToListAsync(cancellationToken);

            return new PagedResponse<IEnumerable<StockListItemDto>>(
                items,
                pageNumber,
                pageSize,
                totalCount);
        }

        public async Task<StockSummaryDto> GetStockSummaryAsync(Guid tenantId, Guid branchId, CancellationToken cancellationToken)
        {
            var balances = _context.StockBalances
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.BranchId == branchId);

            return new StockSummaryDto
            {
                TotalCount = await balances.CountAsync(cancellationToken),
                LowCount = await balances.WhereLevel(StockLevel.Low).CountAsync(cancellationToken),
                OutCount = await balances.WhereLevel(StockLevel.Out).CountAsync(cancellationToken)
            };
        }

        // Joins the product, its variant (if any) and its unit from Catalog's tables.
        private IQueryable<StockListItemDto> WithCatalogNames(IQueryable<StockBalance> balances)
        {
            return
                from balance in balances
                join product in _context.Set<InventoryProductReadModel>()
                    on new { balance.TenantId, Id = balance.ProductId }
                    equals new { product.TenantId, product.Id }
                join unit in _context.Set<InventoryUnitReadModel>()
                    on product.UnitId equals unit.Id
                join variantRow in _context.Set<InventoryVariantReadModel>()
                    on new { balance.TenantId, Id = balance.ProductVariantId }
                    equals new { variantRow.TenantId, Id = (Guid?)variantRow.Id } into variantRows
                from variant in variantRows.DefaultIfEmpty()
                select new StockListItemDto
                {
                    Id = balance.Id,
                    BranchId = balance.BranchId,
                    ProductId = balance.ProductId,
                    ProductVariantId = balance.ProductVariantId,
                    ProductNameEn = product.NameEn,
                    ProductNameAr = product.NameAr,
                    // Not "variant != null": the variant has no key here, so SQL can't compare it.
                    VariantName = variant!.Name,
                    Sku = balance.ProductVariantId != null ? variant.Sku : product.Sku,
                    UnitSymbol = unit.Symbol,
                    IsDecimalAllowed = unit.IsDecimalAllowed,
                    QuantityOnHand = balance.QuantityOnHand,
                    QuantityReserved = balance.QuantityReserved,
                    LowStockThreshold = balance.LowStockThreshold,
                    RowVersion = balance.RowVersion,
                    CreatedAt = balance.CreatedAt,
                    UpdatedAt = balance.UpdatedAt
                };
        }
    }
}

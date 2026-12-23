using Pos.InventoryService.Application.Features.StockBalances.DTOs;
using Pos.InventoryService.Application.Features.StockBalances.Queries.GetBalancesQuery;
using Pos.InventoryService.Domain.Models;
using System;
using System.Collections.Generic;
using System.Text;

namespace Pos.InventoryService.Infrastructure.Persistence.QueryExtensions
{
    public static class StockBalanceQueryExtension
    {
        public static IQueryable<StockBalance> ApplyFilters(
            this IQueryable<StockBalance> query,
            Guid tenantId,
            StockBalanceFilter? filter)
        {
            query = query.Where(x => x.TenantId == tenantId);

            if (filter == null)
                return query;

            if (filter.BranchId!=Guid.Empty)
                query = query.Where(x => x.BranchId == filter.BranchId);

            if (filter.ProductId != Guid.Empty)
                query = query.Where(x => x.ProductId == filter.ProductId);

            if (filter.ProductVariantId.HasValue)
                query = query.Where(x => x.ProductVariantId == filter.ProductVariantId.Value);

            if (filter.QuantityOnHand.HasValue)
                query=query.Where(x=>x.QuantityOnHand == filter.QuantityOnHand);



            if (filter.QuantityReserved.HasValue)
                query = query.Where(x => x.QuantityReserved == filter.QuantityReserved.Value);

            if (filter.LowStockThreshold.HasValue)
                query = query.Where(x => x.LowStockThreshold == filter.LowStockThreshold.Value);

            if (filter.LowStockOnly)
                query = query.Where(x => x.QuantityOnHand <= x.LowStockThreshold);

            if (filter.Level.HasValue)
                query = query.WhereLevel(filter.Level.Value);

            return query;
        }

        /// <summary>The one place that says what "low" and "out of stock" mean.</summary>
        public static IQueryable<StockBalance> WhereLevel(this IQueryable<StockBalance> query, StockLevel level)
        {
            return level switch
            {
                StockLevel.Out => query.Where(x => x.QuantityOnHand <= 0),

                StockLevel.Low => query.Where(x =>
                    x.QuantityOnHand > 0 &&
                    x.LowStockThreshold > 0 &&
                    x.QuantityOnHand <= x.LowStockThreshold),

                _ => query.Where(x =>
                    x.QuantityOnHand > 0 &&
                    (x.LowStockThreshold <= 0 || x.QuantityOnHand > x.LowStockThreshold))
            };
        }

        public static IQueryable<StockListItemDto> ApplySearch(this IQueryable<StockListItemDto> query, string? search)
        {
            if (string.IsNullOrWhiteSpace(search))
                return query;

            search = search.Trim();

            return query.Where(x =>
                x.ProductNameEn.Contains(search) ||
                (x.ProductNameAr != null && x.ProductNameAr.Contains(search)) ||
                (x.VariantName != null && x.VariantName.Contains(search)) ||
                (x.Sku != null && x.Sku.Contains(search)));
        }

        public static IQueryable<StockListItemDto> ApplyOrdering(
            this IQueryable<StockListItemDto> query,
            StockBalanceOrderKey orderKey,
            bool orderDescending)
        {
            var orderedQuery = orderKey switch
            {

                StockBalanceOrderKey.CreatedAt => orderDescending
                    ? query.OrderByDescending(x => x.CreatedAt)
                    : query.OrderBy(x => x.CreatedAt),

                StockBalanceOrderKey.UpdatedAt => orderDescending
                    ? query.OrderByDescending(x => x.UpdatedAt)
                    : query.OrderBy(x => x.UpdatedAt),

                StockBalanceOrderKey.QuantityOnHand => orderDescending
                    ? query.OrderByDescending(x => x.QuantityOnHand)
                    : query.OrderBy(x => x.QuantityOnHand),

                StockBalanceOrderKey.LowStockThreshold => orderDescending
                    ? query.OrderByDescending(x => x.LowStockThreshold)
                    : query.OrderBy(x => x.LowStockThreshold),

                StockBalanceOrderKey.ProductName => orderDescending
                    ? query.OrderByDescending(x => x.ProductNameEn).ThenByDescending(x => x.VariantName)
                    : query.OrderBy(x => x.ProductNameEn).ThenBy(x => x.VariantName),

                _ => query.OrderBy(x => x.CreatedAt)
            };

            return orderedQuery.ThenBy(x => x.Id);
        }
    }
}

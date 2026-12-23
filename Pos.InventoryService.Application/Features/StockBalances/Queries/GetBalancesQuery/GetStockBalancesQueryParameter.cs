using Pos.InventoryService.Application.Parameters;

namespace Pos.InventoryService.Application.Features.StockBalances.Queries.GetBalancesQuery
{
    public class GetStockBalancesQueryParameter: RequestParameter<StockBalanceOrderKey>
    {
        public StockBalanceFilter? Filter { get; set; }
    }

    public class StockBalanceFilter
    {
        public Guid BranchId { get; set; }
        public Guid ProductId { get; set; }
        public bool LowStockOnly { get; set; }

        /// <summary>Part of a product name, a variant name or a SKU.</summary>
        public string? Search { get; set; }

        public StockLevel? Level { get; set; }
        public Guid? ProductVariantId { get; set; }
        public decimal? QuantityOnHand { get; set; }
        public decimal? QuantityReserved { get; set; }
        public decimal? LowStockThreshold { get; set; }

    }

    public enum StockBalanceOrderKey
    {
        CreatedAt,
        UpdatedAt,
        QuantityOnHand,
        LowStockThreshold,
        ProductName
    }

    /// <summary>Every item is in exactly one level.</summary>
    public enum StockLevel
    {
        /// <summary>Above its low-stock level, or it has none (0).</summary>
        InStock,

        /// <summary>Something left, but at or under its low-stock level.</summary>
        Low,

        /// <summary>Nothing left.</summary>
        Out
    }
}

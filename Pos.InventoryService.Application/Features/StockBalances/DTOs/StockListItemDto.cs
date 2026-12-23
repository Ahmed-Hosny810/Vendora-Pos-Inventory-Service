namespace Pos.InventoryService.Application.Features.StockBalances.DTOs
{
    /// <summary>One item's stock at one branch, with the names a screen needs.</summary>
    public class StockListItemDto
    {
        public Guid Id { get; set; }
        public Guid BranchId { get; set; }
        public Guid ProductId { get; set; }
        public Guid? ProductVariantId { get; set; }

        public string ProductNameEn { get; set; } = string.Empty;
        public string? ProductNameAr { get; set; }
        public string? VariantName { get; set; }

        /// <summary>The variant's SKU when there is a variant, otherwise the product's.</summary>
        public string? Sku { get; set; }

        public string UnitSymbol { get; set; } = string.Empty;
        public bool IsDecimalAllowed { get; set; }

        public decimal QuantityOnHand { get; set; }
        public decimal QuantityReserved { get; set; }
        public decimal AvailableQuantity => QuantityOnHand - QuantityReserved;
        public decimal LowStockThreshold { get; set; }

        public byte[] RowVersion { get; set; } = Array.Empty<byte>();
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}

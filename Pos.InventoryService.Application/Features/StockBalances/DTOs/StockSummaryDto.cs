namespace Pos.InventoryService.Application.Features.StockBalances.DTOs
{
    /// <summary>How many items a branch has, and how many are low or out of stock.</summary>
    public class StockSummaryDto
    {
        public int TotalCount { get; set; }
        public int LowCount { get; set; }
        public int OutCount { get; set; }
    }
}

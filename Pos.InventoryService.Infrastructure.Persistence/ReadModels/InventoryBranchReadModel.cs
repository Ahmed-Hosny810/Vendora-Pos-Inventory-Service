
namespace Pos.InventoryService.Infrastructure.Persistence.ReadModels
{
    public class InventoryBranchReadModel
    {
        public string NameEn { get; set; } = string.Empty;
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class InventoryProductReadModel
    {
        public string NameEn { get; set; } = string.Empty;
        public string? NameAr { get; set; }
        public string? Sku { get; set; }
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public Guid UnitId { get; set; }
        public string Status { get; set; } = string.Empty;
        public bool TrackInventory { get; set; }
    }

    public class InventoryVariantReadModel
    {
        public string Name { get; set; } = string.Empty;
        public string? Sku { get; set; }
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public Guid ProductId { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class InventoryUnitReadModel
    {
        public Guid Id { get; set; }
        public Guid? TenantId { get; set; }
        public string Symbol { get; set; } = string.Empty;
        public bool IsDecimalAllowed { get; set; }
    }
}

namespace Pos.InventoryService.Application.Events;

public record StockTransferRequested(
    Guid EventId,
    Guid TenantId,
    Guid TransferId,
    string TransferNumber,
    Guid FromBranchId,
    Guid ToBranchId,
    Guid RequestedByUserId,
    int ItemCount,
    DateTime OccurredAt,
    string? FromBranchName,
    string? ToBranchName);

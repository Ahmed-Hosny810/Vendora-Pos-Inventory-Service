namespace Pos.InventoryService.Domain.Constants;

/// <summary>Fixed words, so screens can translate them. What the user typed goes in the note.</summary>
public static class QuickAdjustmentReason
{
    public const string Received = "Received";
    public const string CustomerReturn = "CustomerReturn";
    public const string Found = "Found";
    public const string Damaged = "Damaged";
    public const string Lost = "Lost";
    public const string SupplierReturn = "SupplierReturn";
    public const string Count = "Count";

    /// <summary>Needs a note.</summary>
    public const string Other = "Other";

    public static readonly IReadOnlyList<string> All =
        [Received, CustomerReturn, Found, Damaged, Lost, SupplierReturn, Count, Other];
}

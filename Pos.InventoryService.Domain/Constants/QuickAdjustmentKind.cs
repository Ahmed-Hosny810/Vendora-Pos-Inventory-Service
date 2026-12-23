namespace Pos.InventoryService.Domain.Constants;

/// <summary>What the quantity of a quick adjustment means.</summary>
public static class QuickAdjustmentKind
{
    public const string Add = "Add";
    public const string Remove = "Remove";

    /// <summary>The quantity is what was counted on the shelf.</summary>
    public const string SetCount = "SetCount";

    public static readonly IReadOnlyList<string> All = [Add, Remove, SetCount];
}

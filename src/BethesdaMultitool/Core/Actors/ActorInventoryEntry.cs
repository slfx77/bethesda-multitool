namespace BethesdaMultitool.Core.Actors;

/// <summary>An inventory declaration or eligible branch, retaining ownership and leveled-list metadata.</summary>
internal sealed record ActorInventoryEntry(uint ItemFormId, string Name, long Count, uint SourceActor,
    int Depth, string Status, ushort? RequiredLevel = null, byte? ChanceNone = null, byte? Flags = null,
    uint? GlobalFormId = null, uint? OwnerFormId = null, float? ItemCondition = null)
{
    /// <summary>Validated snapshot chance used by seeded generation, including an authored global override.</summary>
    internal float? ResolvedChanceNone { get; init; }

    /// <summary>The exact winning plugin of the actor or template declaring this stack, when resolved.</summary>
    internal string? SourceActorPlugin { get; init; }

    /// <summary>The plugin owning the item FormID, independent of later record overrides.</summary>
    internal string? ItemDefiningPlugin { get; init; }

    /// <summary>The exact winning item-record plugin; absent lookup evidence remains unknown.</summary>
    internal string? ItemWinningPlugin { get; init; }

    /// <summary>The immediate declaring Skyrim NPC or LVLI, independent of the root actor.</summary>
    internal uint? DeclaringRecordFormId { get; init; }
    internal string? DeclaringRecordPlugin { get; init; }

    /// <summary>A source-inspection limitation; no roll, inheritance or count multiplication is implied.</summary>
    internal IReadOnlyList<string> InspectionIssues { get; init; } = [];

    /// <summary>The untouched four COED union bytes; the arm remains unknown until the owner type is proved.</summary>
    internal uint? OwnershipRawOwnerFormId { get; init; }
    internal uint? OwnershipRawValue { get; init; }
    internal uint? OwnershipConditionBits { get; init; }
    internal uint? OwnershipGlobalFormId { get; init; }
    internal int? OwnershipRequiredRank { get; init; }

    /// <summary>The finite, authored GLOB value and its winning source; never a resolved runtime chance.</summary>
    internal float? DeclaredGlobalValue { get; init; }
    internal string? GlobalWinningPlugin { get; init; }

    /// <summary>Optional Skyrim preview role: Inventory or DefaultOutfit. These outputs are never interchangeable.</summary>
    internal string? DeclarationGroup { get; init; }
}

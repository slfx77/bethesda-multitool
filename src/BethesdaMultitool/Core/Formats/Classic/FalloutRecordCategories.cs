namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Fallout's and Fallout 2's synthesized record types (<see cref="FalloutInstallRecords" />) in the categories the
///     plugin games use: scripts and message files under Quests &amp; Dialogue (scripts first, as the plugin games list
///     theirs), prototypes under World Objects. The same order is <c>stats</c>'. The grouping is ours: the games have
///     no record categories of their own. Before it every Fallout record sat under the tree's "Other Records".
/// </summary>
internal static class FalloutRecordCategories
{
    /// <summary>The table, in display order.</summary>
    public static IReadOnlyList<ClassicRecordCategoryRow> Rows { get; } =
    [
        new(FalloutScriptRecordSource.RecordType, "Quests & Dialogue", "Scripts", "Quests & Dialogue"),
        new(FalloutMessageRecordSource.RecordType, "Quests & Dialogue", "Message Files", "Quests & Dialogue"),
        new(FalloutRecordSource.PrototypeRecordType, "World Objects", "Prototypes", "World")
    ];
}

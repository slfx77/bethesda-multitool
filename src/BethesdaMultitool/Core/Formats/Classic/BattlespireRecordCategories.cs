namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Battlespire's synthesized record types (<see cref="BattlespireRecordSource" />) in the categories the plugin
///     games use, as Daggerfall's table places its own (<see cref="DaggerfallRecordCategories" />): TXT.BSA's texts
///     (talk tables, talkcheck files, item tables and notes) under Quests &amp; Dialogue, as Daggerfall's TEXT.RSC
///     text; the levels and the meshes they place under World Objects; BSI.BSA's images under Graphics. The same order
///     is <c>stats</c>'. The grouping is ours: GAME.EXE has no record categories. Before it every Battlespire record
///     sat under the tree's "Other Records" by its bare signature (look 114, ticket B1).
/// </summary>
internal static class BattlespireRecordCategories
{
    /// <summary>The table, in display order.</summary>
    public static IReadOnlyList<ClassicRecordCategoryRow> Rows { get; } =
    [
        new(BattlespireRecordSource.TextRecordType, "Quests & Dialogue", "Texts", "Quests & Dialogue"),
        new(BattlespireTalkRowRecords.RecordType, "Quests & Dialogue",
            ClassicRecordWords.Get(ClassicRecordWords.TalkRows), "Quests & Dialogue"),
        new(BattlespireRecordSource.LevelRecordType, "World Objects", "Levels", "World"),
        new(BattlespireRecordSource.MeshRecordType, "World Objects", "Meshes", "World"),
        new(BattlespireRecordSource.ImageRecordType, "Graphics", "Images", "Graphics & Audio")
    ];
}

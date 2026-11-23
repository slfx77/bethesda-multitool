namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Daggerfall's synthesized record types (<see cref="DaggerfallRecordSource" />) in the
///     categories the plugin games use. Creatures under Characters; quests, books and TEXT.RSC text under Quests &amp; Dialogue; locations,
///     blocks, ARCH3D meshes and regions under World Objects; movies under Graphics; sounds and songs under Audio.
///     The order is the declared order of those categories' rows (quests before books before text; locations and
///     blocks first, meshes where statics sit, regions last; sounds before music), and the same order is
///     <c>stats</c>'. The grouping is ours: FALL.EXE has no record categories.
/// </summary>
internal static class DaggerfallRecordCategories
{
    /// <summary>The table, in display order.</summary>
    public static IReadOnlyList<ClassicRecordCategoryRow> Rows { get; } =
    [
        new(DaggerfallRecordSource.CreatureRecordType, "Characters", "Creatures", "Characters"),
        new(DaggerfallRecordSource.QuestRecordType, "Quests & Dialogue", "Quests", "Quests & Dialogue"),
        new(DaggerfallRecordSource.BookRecordType, "Quests & Dialogue", "Books", "Quests & Dialogue"),
        new(DaggerfallRecordSource.TextRecordType, "Quests & Dialogue", "Text", "Quests & Dialogue"),
        new(DaggerfallRecordSource.LocationRecordType, "World Objects", "Locations", "World"),
        new(DaggerfallRecordSource.BlockRecordType, "World Objects", "Blocks", "World"),
        new(DaggerfallRecordSource.MeshRecordType, "World Objects", "Meshes", "World"),
        new(DaggerfallRecordSource.RegionRecordType, "World Objects", "Regions", "World"),
        new(DaggerfallRecordSource.VideoRecordType, "Graphics", "Movies", "Graphics & Audio"),
        new(DaggerfallRecordSource.SoundRecordType, "Audio", "Sounds", "Graphics & Audio"),
        new(DaggerfallRecordSource.MusicRecordType, "Audio", "Music", "Graphics & Audio")
    ];
}

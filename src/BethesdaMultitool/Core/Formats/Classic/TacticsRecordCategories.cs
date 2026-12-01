namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Fallout Tactics' synthesized record types (<see cref="TacticsRecordSource" />) in the categories the plugin games
///     use: missions and their triggers under Quests &amp; Dialogue (a mission is the campaign's unit of story, with
///     its briefing, objectives and scripted triggers, as Daggerfall's quests are), the actor templates and character
///     files under Characters, and every other entity template under World Objects. The same order is <c>stats</c>'.
///     The grouping is ours: BOS.exe has no record categories. Before it every Tactics record sat under the tree's
///     "Other Records".
/// </summary>
internal static class TacticsRecordCategories
{
    /// <summary>The table, in display order.</summary>
    public static IReadOnlyList<ClassicRecordCategoryRow> Rows { get; } =
    [
        new(TacticsRecordSource.MissionRecordType, "Quests & Dialogue", "Missions", "Quests & Dialogue"),
        new(TacticsTriggerRecords.RecordType, "Quests & Dialogue", "Triggers", "Quests & Dialogue"),
        new(TacticsTemplateRecords.ActorRecordType, "Characters", "Actor Templates", "Characters"),
        new(TacticsTemplateRecords.CharacterRecordType, "Characters", "Character Files", "Characters"),
        new(TacticsTemplateRecords.EntityRecordType, "World Objects", "Entity Templates", "World")
    ];
}

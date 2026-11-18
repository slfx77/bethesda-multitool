namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>An Oblivion PSP <c>rwID_QUESTS</c> resource as <see cref="OblivionPspQuestReader" /> read it.</summary>
/// <param name="Family">The record layout the stored pairs name.</param>
/// <param name="Container">The block container; every record's block offset counts from its block's first byte.</param>
/// <param name="Quests">The Quest records, stored order.</param>
/// <param name="Findings">
///     The reader's value findings and content notes, in walking order: values read and kept that lie outside what every
///     retail resource holds (<see cref="OblivionPspFindingClass.ValueFinding" />), and authored oddities measured in retail
///     (<see cref="OblivionPspFindingClass.ContentNote" />). The container's own notes are in <see cref="OblivionPspQuestResource.Container" />.
/// </param>
internal sealed record OblivionPspQuestResource(
    OblivionPspQuestFamily Family,
    OblivionPspBlockResource Container,
    IReadOnlyList<OblivionPspQuest> Quests,
    IReadOnlyList<OblivionPspFinding> Findings);

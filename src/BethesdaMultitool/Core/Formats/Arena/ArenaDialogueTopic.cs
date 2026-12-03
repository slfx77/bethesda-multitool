using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     One bargaining situation in a shop table or in an informant's numbered artifact block
///     (<c>DialogTopicRecord.Classic</c>). Public so the public record can hold it; its members are internal and it has
///     no constructor parameters, so the reflective walkers and the model-graph populator, which build every concrete
///     ClassicDialogueTopic, neither read its members nor need its arguments (as FalloutTopicDetail).
/// </summary>
public sealed class ArenaDialogueTopic : ClassicDialogueTopic
{
    private static readonly string[] SituationKeys =
    [
        "Dialogue_Arena_Opening", "Dialogue_Arena_Deal", "Dialogue_Arena_Refusal",
        "Dialogue_Arena_WalkAway", "Dialogue_Arena_CounterOffer"
    ];

    /// <summary>The table the situation belongs to.</summary>
    internal ArenaHaggleKind Kind { get; init; }

    /// <summary>The situation's index, 0 to 4: opening, deal, refusal, walk away, counter-offer.</summary>
    internal int Situation { get; init; }

    /// <summary>An informant situation's artifact index; null for a shop situation.</summary>
    internal int? Artifact { get; init; }

    /// <summary>The catalog the situation's rows are written in.</summary>
    internal IStringCatalog Strings { get; init; } = null!;

    internal bool IsInformant => Artifact.HasValue;
    internal bool IsInformantDeal => IsInformant && Situation == 1;

    internal string Title
    {
        get
        {
            var text = Strings.GetString(SituationKeys[Situation]);
            return Artifact.HasValue ? Strings.Format("Dialogue_Arena_ArtifactSituation", Artifact.Value, text) : text;
        }
    }

    internal override bool PlayerSpeaks => false;
    internal override string? PickerDetail() => null;

    internal override List<DetailRow> StepDetails()
    {
        List<DetailRow> rows =
        [
            new(Strings.GetString("ClassicRecord_Source"), ArenaHaggleText.FileNameFor(Kind)),
            new(Strings.GetString("Dialogue_Arena_Situation"), Situation.ToString(Strings.Culture))
        ];
        if (Artifact.HasValue)
        {
            rows.Add(new DetailRow(Strings.GetString("Dialogue_Arena_ArtifactIndex"),
                Artifact.Value.ToString(Strings.Culture)));
        }
        return rows;
    }

    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source) => [];
    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings) =>
        null;
}

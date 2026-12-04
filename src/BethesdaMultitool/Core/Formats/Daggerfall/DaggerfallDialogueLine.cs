using BethesdaMultitool.Core.EsmView.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     One alternative stored in its quest message (<c>DialogueRecord.Classic</c>). Public so the public record can
///     hold it; its members are internal, so no reflective walker reads them.
/// </summary>
public sealed class DaggerfallDialogueLine : ClassicDialogueLine
{
    /// <summary>The step the alternative belongs to.</summary>
    internal DaggerfallDialogueTopic Topic { get; init; } = null!;

    /// <summary>The alternative's place among its step's alternatives, counted from 1.</summary>
    internal int Ordinal { get; init; }

    /// <inheritdoc />
    internal override string Label => Ordinal.ToString(Topic.Strings.Culture);

    internal override string? SpeakerRoleKey => Topic.Quest.OffersOnLoadInGame &&
        Topic.Step.MessageId is 1000 or 1001 or 1002 ? "Dialogue_Speaker_QuestGiver" : null;

    /// <inheritdoc />
    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings) => string.Empty;

    /// <inheritdoc />
    internal override string? Note(IStringCatalog strings) => null;

    /// <inheritdoc />
    internal override ResponseWhen Conditions() => ResponseWhen.None;

    /// <inheritdoc />
    internal override List<DetailRow> Details() => Topic.StepDetails();

    /// <inheritdoc />
    internal override string? EndLine(IStringCatalog strings) => null;

    /// <inheritdoc />
    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings) =>
        shown.Count > 1 ? strings.Format("Dialogue_Daggerfall_Alternatives", shown.Count) : string.Empty;

    /// <inheritdoc />
    internal override string? OrderNote(IStringCatalog strings) => null;
}

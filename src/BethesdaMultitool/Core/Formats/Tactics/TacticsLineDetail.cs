using BethesdaMultitool.Core.EsmView.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>What a row of a Fallout Tactics Dialogue view stands for (TAC-SPEECH).</summary>
internal enum TacticsLineKind
{
    /// <summary>One of a speech node's rows: a line the game may choose, or a key it never chooses (no line).</summary>
    Row,

    /// <summary>A speech node no row of which names a key: the game plays nothing.</summary>
    Empty,

    /// <summary>The mission's briefing.</summary>
    Briefing,

    /// <summary>One <c>Display World Text</c> action's text.</summary>
    WorldText,

    /// <summary>One <c>Add text to Debrief text list</c> action's text.</summary>
    Debrief
}

/// <summary>
///     The Fallout Tactics row a Dialogue view record stands for (<c>DialogueRecord.Classic</c>, TAC-SPEECH): one row
///     of a speech node (its slot, key, line, voice and the event it posts when chosen), a node with no row, or one of
///     the mission's fixed texts. The record is a view row, never a stored record. Its words come from
///     TacticsDialoguePane and TacticsDialogueDetails. The game offers no choice: a row has no reply and no condition;
///     which row plays is the game's random pick, said by the count line. Public so the public record can hold it; its
///     members are internal.
/// </summary>
public sealed class TacticsLineDetail : ClassicDialogueLine
{
    /// <summary>What the row stands for.</summary>
    internal TacticsLineKind Kind { get; init; }

    /// <summary>The mission the row belongs to.</summary>
    internal TacticsDialogueMission Mission { get; init; } = null!;

    /// <summary>
    ///     The node of a <see cref="TacticsLineKind.Row" /> or <see cref="TacticsLineKind.Empty" /> row; else null.
    /// </summary>
    internal TacticsSpeechPlay? Play { get; init; }

    internal override bool HasSpeakerIdentity => Play is { Speakers.Count: > 0 };

    /// <summary>A <see cref="TacticsLineKind.Row" /> row's row; else null.</summary>
    internal TacticsSpeechLine? Row { get; init; }

    /// <summary>A fixed text's text; else null.</summary>
    internal TacticsSpeechText? Text { get; init; }

    /// <summary>A fixed text's place in its topic, from 1.</summary>
    internal int Place { get; init; } = 1;

    /// <summary>A node row's slot ("Random 1" is 1), else its place.</summary>
    internal override string Label =>
        (Row is { } row ? row.Slot + 1 : Place).ToString(Mission.Strings.Culture);

    /// <summary>A node row's speaker (the units the mission names for it); a fixed text's window.</summary>
    /// <param name="speakerFormId">The record's speaker view id, or null.</param>
    /// <param name="speakerName">The name of a speaker id.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The speaker's words.</returns>
    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(speakerName);
        ArgumentNullException.ThrowIfNull(strings);
        return speakerFormId is > 0 ? speakerName(speakerFormId) : TacticsDialoguePane.WindowWords(Kind, strings);
    }

    /// <inheritdoc />
    internal override string? Note(IStringCatalog strings) => TacticsDialoguePane.Note(this, strings);

    /// <summary>No condition: the game tests none before it picks a row (a node holds none).</summary>
    /// <returns>No lines.</returns>
    internal override ResponseWhen Conditions() => ResponseWhen.None;

    /// <inheritdoc />
    internal override List<DetailRow> Details() => TacticsDialogueDetails.Row(this);

    /// <inheritdoc />
    internal override string? EndLine(IStringCatalog strings) => TacticsDialoguePane.EndLine(this, strings);

    /// <inheritdoc />
    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(shown);
        return TacticsDialoguePane.CountLine(this, shown.Count, strings);
    }

    /// <inheritdoc />
    internal override string? OrderNote(IStringCatalog strings) => TacticsDialoguePane.OrderNote(this, strings);
}

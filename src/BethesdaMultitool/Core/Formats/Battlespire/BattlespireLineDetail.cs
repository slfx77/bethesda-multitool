using BethesdaMultitool.Core.EsmView.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>What a row of a Battlespire Dialogue view stands for (BS-TALK-VIEW-2).</summary>
internal enum BattlespireLineKind
{
    /// <summary>The NPC line of a step, as the game draws it: the step topic's one row.</summary>
    Step,

    /// <summary>One way a conversation starts, in the game's order: a row of the talker's start list.</summary>
    Start,

    /// <summary>What a reply whose GoTo reads END leads to: the conversation ends.</summary>
    End,

    /// <summary>One entry of a reply's random GoTo, in the order the game tries them.</summary>
    RandomEntry
}

/// <summary>
///     The Battlespire row a Dialogue view record stands for (<c>DialogueRecord.Classic</c>, BS-TALK-VIEW-2): a step's
///     NPC line, a start, the end a reply leads to, or a random entry, with the step it shows when it shows one. The
///     record is a view row, never a stored record. Its words come from BattlespireDialoguePane and
///     BattlespireDialogueDetails; the game's defects are carried as the game behaves (a step that hangs, a start whose
///     code no line holds, a status message that opens no conversation), each with a plain note. Public so the public
///     record can hold it; its members are internal.
/// </summary>
public sealed class BattlespireLineDetail : ClassicDialogueLine
{
    /// <summary>What the row stands for.</summary>
    internal BattlespireLineKind Kind { get; init; }

    /// <summary>The talker the row belongs to.</summary>
    internal BattlespireDialogueTalker Talker { get; init; } = null!;

    /// <summary>The row's place in its topic, from 1 (its number column).</summary>
    internal int Place { get; init; } = 1;

    /// <summary>
    ///     The step whose NPC line the row shows: a step row's own, a conversation start's, a random entry's target;
    ///     null for an end, a status start and a start whose code no line holds.
    /// </summary>
    internal BattlespireTalkStep? Step { get; init; }

    /// <summary>A start row's start; null for the other kinds.</summary>
    internal BattlespireTalkStart? Start { get; init; }

    /// <summary>An end's or a random entry's reply (whose GoTo it is); null for the other kinds.</summary>
    internal BattlespireTalkReply? Reply { get; init; }

    /// <summary>A random entry's entry; null for the other kinds.</summary>
    internal BattlespireTalkRandomEntry? Entry { get; init; }

    /// <inheritdoc />
    internal override string Label => Place.ToString(Talker.Strings.Culture);

    /// <summary>The talker, named by its table's title (the speaker view id's name).</summary>
    /// <param name="speakerFormId">The record's speaker view id.</param>
    /// <param name="speakerName">The name of a speaker id.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The speaker's words.</returns>
    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(speakerName);
        ArgumentNullException.ThrowIfNull(strings);
        return speakerFormId is > 0 ? speakerName(speakerFormId) : strings.GetString("Dialogue_Speaker_Unnamed");
    }

    /// <inheritdoc />
    internal override string? Note(IStringCatalog strings) => BattlespireDialoguePane.Note(this, strings);

    /// <summary>A start's condition, or a random entry's range; nothing for a step's line and an end.</summary>
    /// <returns>The lines, in the catalog the view was built in.</returns>
    internal override ResponseWhen Conditions()
    {
        var strings = Talker.Strings;
        if (Kind == BattlespireLineKind.Start && Start is { } start)
        {
            return new ResponseWhen([BattlespireDialoguePane.StartLine(start, Talker.FixedFlags, strings)], null, null,
                null, null, null);
        }

        if (Kind == BattlespireLineKind.RandomEntry && Entry is { } entry)
        {
            return new ResponseWhen([BattlespireDialoguePane.RangeLine(entry, strings)], null, null, null, null, null);
        }

        return ResponseWhen.None;
    }

    /// <inheritdoc />
    internal override List<DetailRow> Details() => BattlespireDialogueDetails.Row(this);

    /// <inheritdoc />
    internal override string? EndLine(IStringCatalog strings) => BattlespireDialoguePane.EndLine(this, strings);

    /// <inheritdoc />
    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(shown);
        return BattlespireDialoguePane.CountLine(Kind, shown.Count, strings);
    }

    /// <inheritdoc />
    internal override string? OrderNote(IStringCatalog strings) => BattlespireDialoguePane.OrderNote(Kind, strings);

    /// <summary>
    ///     False: a start holds one condition line (its talkcheck line, its talktable counter or its range) and a
    ///     random entry one (its range), in words, since Battlespire has no scripts; so the short form chooses among no
    ///     lines and drops none, and the rule would say what is not so (look 119, T1). The order note says how each
    ///     row is read.
    /// </summary>
    internal override bool ShortFormRuleApplies => false;
}

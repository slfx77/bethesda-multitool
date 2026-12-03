using BethesdaMultitool.Core.EsmView.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>What a row of a Van Buren Dialogue view stands for (VB-SCRIPTS).</summary>
internal enum VanBurenLineKind
{
    /// <summary>A line a node registers (<c>RegisterNodeText</c>), behind its conditions.</summary>
    Line,

    /// <summary>The one row of a node that registers no line.</summary>
    Empty,

    /// <summary>One way a link goes on: a CALL of a node, in code order (its button opens that node).</summary>
    Link,

    /// <summary>One way a link goes on: <c>SetNodeTextFunction("EndDialogue")</c>, the conversation ends.</summary>
    End,

    /// <summary>A start or a reply leading nowhere: no OnStartDialogue, or a link function absent or empty.</summary>
    Missing
}

/// <summary>
///     The Van Buren row a Dialogue view record stands for (<c>DialogueRecord.Classic</c>, VB-SCRIPTS): a node's line,
///     one way on of a link (a node or the end), or a start or reply that leads nowhere. The record is a view row,
///     never a stored record. Public so the public record can hold it; its members are internal.
/// </summary>
public sealed class VanBurenDialogueLine : ClassicDialogueLine
{
    /// <summary>What the row stands for.</summary>
    internal VanBurenLineKind Kind { get; init; }

    /// <summary>The conversation the row belongs to.</summary>
    internal VanBurenDialogueConversation Conversation { get; init; } = null!;

    /// <summary>
    ///     A line's (or a line-less node's) node; a Link row's target, null when the script holds no such node; null
    ///     for the other kinds.
    /// </summary>
    internal VanBurenDialogueNode? Node { get; init; }

    /// <summary>A line's RegisterNodeText event; a Link or End row's alternative; null for the other kinds.</summary>
    internal VanBurenDialogueEvent? Event { get; init; }

    /// <summary>A Link, End or Missing row's link; null for a line and for a start with no link.</summary>
    internal VanBurenDialogueLink? Link { get; init; }

    /// <summary>The row's place in its topic, from 1 (its number column).</summary>
    internal int Place { get; init; } = 1;

    /// <inheritdoc />
    internal override string Label => Place.ToString(Conversation.Strings.Culture);

    /// <summary>A line's speaker (the conversation's); nothing for a row that is no one's speech.</summary>
    /// <param name="speakerFormId">The record's speaker view id, or null.</param>
    /// <param name="speakerName">The name of a speaker id.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The speaker's words.</returns>
    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(speakerName);
        return speakerFormId is > 0 ? speakerName(speakerFormId) : string.Empty;
    }

    /// <inheritdoc />
    internal override string? Note(IStringCatalog strings) => VanBurenDialogueWords.Note(this, strings);

    /// <summary>A line's or a way's conditions, in script terms; nothing for the other kinds.</summary>
    /// <returns>The lines, in the catalog the view was built in.</returns>
    internal override ResponseWhen Conditions()
    {
        return Event is { } happening
            ? new ResponseWhen(VanBurenDialogueWords.ConditionLines(happening, Conversation), null, null, null, null,
                null)
            : ResponseWhen.None;
    }

    /// <inheritdoc />
    internal override List<DetailRow> Details() => VanBurenDialogueWords.LineRows(this);

    /// <summary>A line of a node that registers no reply says so; every other row says itself.</summary>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The end line, or null.</returns>
    internal override string? EndLine(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return Kind is VanBurenLineKind.Line or VanBurenLineKind.Empty && Node is { Replies.Count: 0 }
            ? strings.GetString("Dialogue_VanBuren_End_NoReply")
            : null;
    }

    /// <inheritdoc />
    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(shown);
        return VanBurenDialogueWords.CountLine(Kind, shown.Count, strings);
    }

    /// <inheritdoc />
    internal override string? OrderNote(IStringCatalog strings) => VanBurenDialogueWords.OrderNote(Kind, strings);

    /// <summary>
    ///     False: a row's conditions are the script's own functions, each its own line in script terms, and the order
    ///     note says how they are read; the short form chooses among no stored conditions.
    /// </summary>
    internal override bool ShortFormRuleApplies => false;
}

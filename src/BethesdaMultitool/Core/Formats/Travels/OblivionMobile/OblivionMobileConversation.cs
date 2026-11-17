namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     How a start of an Oblivion mobile script runs (docs/formats/reference/travels-mobile.md, "Oblivion mobile:
///     conversations").
/// </summary>
internal enum OblivionMobileStartKind
{
    /// <summary>Label 1: the loader CALLs it once each time the script is loaded.</summary>
    LevelStart,

    /// <summary>The enter label of a TRIGCELL or TRIGRECT.</summary>
    Enter,

    /// <summary>The leave label of a TRIGCELL or TRIGRECT.</summary>
    Leave,

    /// <summary>The action label of a TRIGCELL or TRIGRECT.</summary>
    Action,

    /// <summary>The death label an ONDEATH sets on the actor of a slot.</summary>
    Death,

    /// <summary>GENLEVEL's action label, at the generated level's entrance.</summary>
    GeneratedAction,

    /// <summary>GENLEVEL's enter label, on the one cell the generator marks.</summary>
    GeneratedEnter,

    /// <summary>The label BINDKEY binds to a key of 0 to 4.</summary>
    BoundKey
}

/// <summary>Whether a start can run more than once in one load of its script (the Repeatable field).</summary>
internal enum OblivionMobileRepeat
{
    /// <summary>Label 1: once each time the script is loaded.</summary>
    OncePerLoad,

    /// <summary>Its own walk leaves every armed cell armed.</summary>
    Yes,

    /// <summary>Its own walk leaves some of its armed cells armed.</summary>
    YesOnSomeCells,

    /// <summary>
    ///     Its own walk leaves none of its cells armed (a death or key start has none), and its arming instructions can
    ///     run again, or its death label is set on two or more actors (depends on play).
    /// </summary>
    OnceEachTimeArmed,

    /// <summary>Once per load of the script.</summary>
    No,

    /// <summary>
    ///     A generated start or the player's death whose walk does not end at LOADSCR, a start whose walk stops, or a
    ///     repeat test that was not computed.
    /// </summary>
    NotKnown,

    /// <summary>The level start runs no STATE0, and this start runs only in state 0.</summary>
    NeverRuns
}

/// <summary>Which channel a conversation entry is drawn in.</summary>
internal enum OblivionMobileTextChannel
{
    /// <summary>SAY or SAYAT: the dialog box, held until FIRE.</summary>
    Dialog,

    /// <summary>MSG: the bottom line; the script does not wait.</summary>
    Prompt,

    /// <summary>SCROLLTEXT, ENDING or CREDITS: a text page.</summary>
    Page,

    /// <summary>The level start's first counting STATE0, from which another start can run between two lines.</summary>
    Marker
}

/// <summary>Who speaks one dialog line, by the speaker rules of SAY and SAYAT.</summary>
internal enum OblivionMobileSpeakerKind
{
    /// <summary>SAYAT on a slot holding a named actor (placed on this walk or at level start).</summary>
    Named,

    /// <summary>SAYAT on slot 0.</summary>
    Player,

    /// <summary>SAYAT on an unnamed actor: the text before its first colon, or no name.</summary>
    Unnamed,

    /// <summary>SAY: the text before its first colon, or no name.</summary>
    FromText,

    /// <summary>SAYAT on a slot empty at level start that other starts fill (depends on play).</summary>
    PlacedElsewhere,

    /// <summary>SAYAT on a slot nothing fills (a defect).</summary>
    Empty,

    /// <summary>SAYAT on a slot after GENLEVEL: whatever the random level placed, or nothing.</summary>
    Generated,

    /// <summary>SAYAT on slot 25 or more: the game faults.</summary>
    PastSlots,

    /// <summary>A listing line no start reaches.</summary>
    Unreached
}

/// <summary>A start named by a speaker note, with its short words.</summary>
/// <param name="Label">The start label.</param>
/// <param name="Short">How it starts, in a few words (<c>entering cell (0,0)</c>).</param>
internal sealed record OblivionMobileStartReference(byte Label, string Short);

/// <summary>
///     One arming line of a start: one arming instruction, with every start whose walk executes it
///     (docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations").
/// </summary>
/// <param name="Kind">How the start runs.</param>
/// <param name="Label">The start label.</param>
/// <param name="ArmedAt">The arming instruction's offset; null for the level start.</param>
/// <param name="ArmedBy">The starts whose walks execute it, ascending; empty for the level start.</param>
/// <param name="Short">How it starts, in a few words.</param>
/// <param name="Text">The whole line of the Starts field.</param>
/// <param name="Repeat">This line's repeat class.</param>
internal sealed record OblivionMobileConversationStart(
    OblivionMobileStartKind Kind,
    byte Label,
    int? ArmedAt,
    IReadOnlyList<byte> ArmedBy,
    string Short,
    string Text,
    OblivionMobileRepeat Repeat);

/// <summary>
///     Who speaks one dialog line (docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations").
/// </summary>
/// <param name="Kind">Which speaker rule gave it.</param>
/// <param name="Name">The name shown: a slot's name, the player's, the colon rule's, the names other starts place, each already escaped for display, joined by " or "; null for none.</param>
/// <param name="Slot">SAYAT's slot; null for SAY.</param>
/// <param name="Icon">SAYAT's icon; null for SAY.</param>
/// <param name="SourceMnemonic">The SPAWN, DESPAWN, GENLEVEL or ENDING behind the slot's state; null when nothing touched it.</param>
/// <param name="SourceOffset">That instruction's offset, or null.</param>
/// <param name="FromLevelStart">The slot's state comes from the level start's end state.</param>
/// <param name="SeedStoppedAt">Where the level start's walk stopped, for a slot from it; null when it did not stop.</param>
/// <param name="ChangedBy">Other starts whose walks SPAWN, DESPAWN or GENLEVEL the slot, ascending (every one; the texts cut at <see cref="OblivionMobileConversations.MaximumChangers" />).</param>
/// <param name="ChangedAfterState0">The offset of the level start's first counting STATE0 when its own walk changes the slot after it; else null.</param>
/// <param name="PlacedBy">The SPAWNs of the slot on other starts' walks, ascending by start (every one; the texts cut as ChangedBy).</param>
/// <param name="ColonName">The name came from the colon rule.</param>
/// <param name="ReplacedName">The name 2007-9-10 draws in place of "Akatosh", or null.</param>
internal sealed record OblivionMobileSpeaker(
    OblivionMobileSpeakerKind Kind,
    string? Name,
    byte? Slot,
    int? Icon,
    string? SourceMnemonic,
    int? SourceOffset,
    bool FromLevelStart,
    int? SeedStoppedAt,
    IReadOnlyList<OblivionMobileStartReference> ChangedBy,
    int? ChangedAfterState0,
    IReadOnlyList<OblivionMobilePlacement> PlacedBy,
    bool ColonName,
    string? ReplacedName);

/// <summary>One SPAWN of a slot on another start's walk.</summary>
/// <param name="StartLabel">The start whose walk executes it.</param>
/// <param name="Short">That start's short words.</param>
/// <param name="Name">The SPAWN's name; null for an unnamed actor.</param>
/// <param name="SpawnOffset">The SPAWN's offset.</param>
internal sealed record OblivionMobilePlacement(byte StartLabel, string Short, string? Name, int SpawnOffset);

/// <summary>One entry of a conversation, in walk order.</summary>
/// <param name="Channel">The channel.</param>
/// <param name="Label">The label whose code holds the instruction.</param>
/// <param name="Offset">The instruction's offset.</param>
/// <param name="Mnemonic">The instruction's mnemonic.</param>
/// <param name="LangId">The lang id; null for inline text and markers.</param>
/// <param name="Text">The resolved text, unescaped; null when the lang id has no text in force, and for a marker.</param>
/// <param name="Speaker">The speaker of a dialog line; null otherwise.</param>
/// <param name="Detail">A prompt's seconds, color and position, or a page's words; null otherwise.</param>
/// <param name="ChinaNote">The China builds' replacement of a prompt's text, or null.</param>
/// <param name="NotDrawn">Why a dialog line is not drawn, or null.</param>
/// <param name="Reach">1 the first time the walk executes the offset, 2 the second, and so on.</param>
internal sealed record OblivionMobileConversationLine(
    OblivionMobileTextChannel Channel,
    byte Label,
    int Offset,
    string Mnemonic,
    int? LangId,
    string? Text,
    OblivionMobileSpeaker? Speaker,
    string? Detail,
    string? ChinaNote,
    string? NotDrawn,
    int Reach);

/// <summary>
///     One start of a script whose walk reaches a dialog line (docs/formats/reference/travels-mobile.md, "Oblivion
///     mobile: conversations").
/// </summary>
/// <param name="Script">The script's file name.</param>
/// <param name="StartLabel">The start label.</param>
/// <param name="Starts">Every arming line, before the cut at <see cref="OblivionMobileConversations.MaximumArmingsListed" />.</param>
/// <param name="Lines">The entries in walk order, at most <see cref="OblivionMobileConversations.MaximumLines" /> plus a marker.</param>
/// <param name="Labels">The labels the walk enters, in first-entry order.</param>
/// <param name="End">How the walk ends.</param>
/// <param name="BetweenLines">Whether another start can run between two of its lines.</param>
/// <param name="Repeat">Whether it can run more than once in one load.</param>
/// <param name="Repeatable">The Repeatable field's words.</param>
/// <param name="Defects">Its defects, at most <see cref="OblivionMobileConversations.MaximumDefects" /> and the cut line.</param>
internal sealed record OblivionMobileConversation(
    string Script,
    byte StartLabel,
    IReadOnlyList<OblivionMobileConversationStart> Starts,
    IReadOnlyList<OblivionMobileConversationLine> Lines,
    IReadOnlyList<byte> Labels,
    string End,
    string BetweenLines,
    OblivionMobileRepeat Repeat,
    string Repeatable,
    IReadOnlyList<string> Defects)
{
    /// <summary>The dialog entries.</summary>
    public int DialogLineCount => Lines.Count(static line => line.Channel == OblivionMobileTextChannel.Dialog);

    /// <summary>The prompt entries.</summary>
    public int PromptCount => Lines.Count(static line => line.Channel == OblivionMobileTextChannel.Prompt);

    /// <summary>The page entries.</summary>
    public int PageCount => Lines.Count(static line => line.Channel == OblivionMobileTextChannel.Page);
}

/// <summary>What one script holds (docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations").</summary>
/// <param name="Conversations">Its conversations, ascending by start label.</param>
/// <param name="SpeakerNotes">The listing note of every SAY and SAYAT before its label's first RET, by offset.</param>
/// <param name="UnreachedDialogLines">The dialog lines no start reaches, one string per label.</param>
/// <param name="ScriptDefects">The script's defects, at most <see cref="OblivionMobileConversations.MaximumScriptDefects" /> and the cut line.</param>
internal sealed record OblivionMobileScriptConversations(
    IReadOnlyList<OblivionMobileConversation> Conversations,
    IReadOnlyDictionary<int, string> SpeakerNotes,
    IReadOnlyList<string> UnreachedDialogLines,
    IReadOnlyList<string> ScriptDefects)
{
    /// <summary>Nothing: a script above the listing's size bound.</summary>
    public static OblivionMobileScriptConversations Empty { get; } = new([], new Dictionary<int, string>(), [], []);
}

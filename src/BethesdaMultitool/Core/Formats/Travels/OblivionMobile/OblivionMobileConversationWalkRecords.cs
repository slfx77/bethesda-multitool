namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     Who a slot holds as a conversation walk fills the slots (docs/formats/reference/travels-mobile.md, "Oblivion
///     mobile: conversations").
/// </summary>
internal enum OblivionMobileWalkOccupancy
{
    /// <summary>Nothing.</summary>
    Empty,

    /// <summary>The player (slot 0).</summary>
    Player,

    /// <summary>An actor with a name.</summary>
    Named,

    /// <summary>An actor without a name.</summary>
    Unnamed,

    /// <summary>Whatever the random level of a GENLEVEL placed, or nothing.</summary>
    Generated
}

/// <summary>One slot's state: who is there, which instruction put it so, and whether it comes from the level start.</summary>
/// <param name="Kind">Who is there.</param>
/// <param name="Name">The actor's name, for a named actor.</param>
/// <param name="Mnemonic">The instruction behind the state, or null when nothing touched the slot.</param>
/// <param name="Offset">That instruction's offset, or null.</param>
/// <param name="FromSeed">The state comes from the level start's end state.</param>
internal sealed record OblivionMobileWalkSlot(
    OblivionMobileWalkOccupancy Kind,
    string? Name,
    string? Mnemonic,
    int? Offset,
    bool FromSeed)
{
    /// <summary>An empty slot nothing touched.</summary>
    public static OblivionMobileWalkSlot Never { get; } = new(OblivionMobileWalkOccupancy.Empty, null, null, null, false);

    /// <summary>The player, as every walk starts with it in slot 0.</summary>
    public static OblivionMobileWalkSlot ThePlayer { get; } =
        new(OblivionMobileWalkOccupancy.Player, null, null, null, false);
}

/// <summary>A rectangle of cells as stored: first from, second from, first to, second to (inclusive).</summary>
/// <param name="FirstFrom">The first coordinate's start.</param>
/// <param name="SecondFrom">The second coordinate's start.</param>
/// <param name="FirstTo">The first coordinate's end.</param>
/// <param name="SecondTo">The second coordinate's end.</param>
internal readonly record struct OblivionMobileCellSpan(int FirstFrom, int SecondFrom, int FirstTo, int SecondTo)
{
    /// <summary>Cells in the span; 0 when a corner runs backwards.</summary>
    public int Count => FirstTo < FirstFrom || SecondTo < SecondFrom
        ? 0
        : (FirstTo - FirstFrom + 1) * (SecondTo - SecondFrom + 1);

    /// <summary>Whether the span is one cell.</summary>
    public bool IsOneCell => FirstFrom == FirstTo && SecondFrom == SecondTo;
}

/// <summary>One trigger write: a TRIGCELL or TRIGRECT's three labels, a clear (255), or every cell (LOADMAP, GENLEVEL).</summary>
/// <param name="Offset">The instruction's offset.</param>
/// <param name="Mnemonic">The instruction's mnemonic.</param>
/// <param name="Every">The write covers every cell.</param>
/// <param name="Span">The cells it covers, when not every cell.</param>
/// <param name="Enter">The enter label it writes.</param>
/// <param name="Leave">The leave label it writes.</param>
/// <param name="Action">The action label it writes.</param>
internal sealed record OblivionMobileCellWrite(
    int Offset,
    string Mnemonic,
    bool Every,
    OblivionMobileCellSpan Span,
    int Enter,
    int Leave,
    int Action)
{
    private const int Cleared = 255;

    /// <summary>A write that clears every cell.</summary>
    public static OblivionMobileCellWrite All(int offset, string mnemonic)
    {
        return new OblivionMobileCellWrite(offset, mnemonic, true, default, Cleared, Cleared, Cleared);
    }

    /// <summary>A write that clears the cells of a span.</summary>
    public static OblivionMobileCellWrite Clear(int offset, string mnemonic, OblivionMobileCellSpan span)
    {
        return new OblivionMobileCellWrite(offset, mnemonic, false, span, Cleared, Cleared, Cleared);
    }

    /// <summary>Whether the write covers a cell.</summary>
    public bool Covers(int first, int second)
    {
        return Every || (first >= Span.FirstFrom && first <= Span.FirstTo && second >= Span.SecondFrom
                         && second <= Span.SecondTo);
    }

    /// <summary>The label of one kind the write leaves.</summary>
    public int LabelOf(OblivionMobileStartKind kind)
    {
        return kind switch
        {
            OblivionMobileStartKind.Enter => Enter,
            OblivionMobileStartKind.Leave => Leave,
            _ => Action
        };
    }
}

/// <summary>A start operand an executed instruction holds, before its range is checked.</summary>
/// <param name="Kind">How it would start its label.</param>
/// <param name="Value">The operand.</param>
/// <param name="Offset">The instruction's offset.</param>
/// <param name="Mnemonic">The instruction's mnemonic.</param>
/// <param name="Label">The label whose code holds the instruction.</param>
/// <param name="Sequence">The walk's executed count when it ran.</param>
/// <param name="WriteIndex">The index of its trigger write, or null.</param>
/// <param name="Span">Its cells, for a trigger.</param>
/// <param name="Slot">Its slot, for ONDEATH.</param>
/// <param name="Key">Its key, for BINDKEY.</param>
internal sealed record OblivionMobileWalkArming(
    OblivionMobileStartKind Kind,
    int Value,
    int Offset,
    string Mnemonic,
    byte Label,
    int Sequence,
    int? WriteIndex,
    OblivionMobileCellSpan? Span,
    int? Slot,
    int? Key);

/// <summary>A SPAWN, DESPAWN or GENLEVEL of a slot 1 to 24.</summary>
/// <param name="Slot">The slot.</param>
/// <param name="Mnemonic">The instruction's mnemonic.</param>
/// <param name="Offset">The instruction's offset.</param>
/// <param name="IsSpawn">The change is a SPAWN.</param>
/// <param name="Name">A SPAWN's name; null for an unnamed actor and every other change.</param>
/// <param name="AfterState0">The walk had run its first counting STATE0.</param>
internal sealed record OblivionMobileSlotChange(
    int Slot,
    string Mnemonic,
    int Offset,
    bool IsSpawn,
    string? Name,
    bool AfterState0);

/// <summary>A SPAWN executed on the walk, any slot.</summary>
/// <param name="Sequence">The walk's executed count when it ran.</param>
/// <param name="Slot">The slot.</param>
/// <param name="Offset">The instruction's offset.</param>
/// <param name="Name">The name operand.</param>
internal sealed record OblivionMobileSpawnEntry(int Sequence, int Slot, int Offset, OblivionMobileScriptOperand Name);

/// <summary>One text entry as the walk met it, before its speaker is finished.</summary>
/// <param name="Channel">The channel.</param>
/// <param name="Label">The label whose code holds it.</param>
/// <param name="Offset">The instruction's offset.</param>
/// <param name="Mnemonic">The instruction's mnemonic.</param>
/// <param name="LangId">The lang id, or null.</param>
/// <param name="Text">The resolved text, or null.</param>
/// <param name="Slot">SAYAT's slot.</param>
/// <param name="Icon">SAYAT's icon.</param>
/// <param name="State">SAYAT's slot state when the line ran; null past slot 24.</param>
/// <param name="Detail">A prompt's or a page's words.</param>
/// <param name="ChinaNote">A prompt's China note.</param>
/// <param name="NotDrawn">Why a dialog line is not drawn.</param>
/// <param name="Reach">How many times the walk has executed the offset, this time included.</param>
internal sealed record OblivionMobileWalkLine(
    OblivionMobileTextChannel Channel,
    byte Label,
    int Offset,
    string Mnemonic,
    int? LangId,
    string? Text,
    int? Slot,
    int? Icon,
    OblivionMobileWalkSlot? State,
    string? Detail,
    string? ChinaNote,
    string? NotDrawn,
    int Reach);

/// <summary>A defect in walk order: a text, the speaker defect of a line, or an ONDEATH on an empty slot.</summary>
/// <param name="Text">The text, or null.</param>
/// <param name="LineIndex">The line whose speaker may be a defect, or -1.</param>
/// <param name="Death">The ONDEATH on an empty slot, or null.</param>
internal sealed record OblivionMobileWalkDefect(string? Text, int LineIndex, OblivionMobileWalkArming? Death)
{
    /// <summary>A defect of fixed text.</summary>
    public static OblivionMobileWalkDefect Of(string text)
    {
        return new OblivionMobileWalkDefect(text, -1, null);
    }
}

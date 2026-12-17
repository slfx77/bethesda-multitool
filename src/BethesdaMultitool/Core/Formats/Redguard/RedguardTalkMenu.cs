namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>A menu of conversation answers in an object's script.</summary>
/// <param name="Map">The map the object stands in.</param>
/// <param name="Actor">The object's label.</param>
/// <param name="Offset">The menu's offset in the script.</param>
/// <param name="Choices">Its answers, in stored order.</param>
internal sealed record RedguardTalkMenu(string Map, string Actor, int Offset, IReadOnlyList<RedguardTalkChoice> Choices)
{
    /// <summary>The object's record.</summary>
    internal uint? ActorRecordId { get; init; }
}

/// <summary>An answer Cyrus can choose, and what it leads to.</summary>
/// <param name="Answer">The number the menu returns for it.</param>
/// <param name="Tag">Its caption's tag in the text database.</param>
/// <param name="Text">Its caption, or the tag when the database has none.</param>
/// <param name="RecordId">The caption's record, or null when the database has none.</param>
/// <param name="Condition">When the menu offers it; null for always.</param>
/// <param name="Lines">The lines every way from it speaks, in script order.</param>
internal sealed record RedguardTalkChoice(int Answer, string Tag, string Text, uint? RecordId, string? Condition,
    IReadOnlyList<RedguardTalkLine> Lines)
{
    /// <summary>The places it can end at, each once; none when not every way was followed.</summary>
    public IReadOnlyList<RedguardTalkEnd> Ends { get; init; } = [];

    /// <summary>Whether every way from it was followed to its end.</summary>
    public bool ReplyComplete { get; init; }
}

/// <summary>A spoken line of an answer.</summary>
/// <param name="Tag">Its tag in the text database.</param>
/// <param name="Text">Its text, or the tag when the database has none.</param>
/// <param name="RecordId">Its record, or null when the database has none.</param>
/// <param name="Voiced">Whether the database holds a recording of it.</param>
/// <param name="Player">Whether Cyrus speaks it.</param>
/// <param name="Offset">The offset of the instruction that speaks it.</param>
internal sealed record RedguardTalkLine(string Tag, string Text, uint? RecordId, bool Voiced, bool Player, int Offset)
{
    /// <summary>The label of the other object that speaks it; null for the menu's own object and for Cyrus.</summary>
    public string? Speaker { get; init; }

    /// <summary>What has to hold for it to be spoken; empty for always.</summary>
    public IReadOnlyList<string> Conditions { get; init; } = [];
}

/// <summary>A place an answer ends at.</summary>
/// <param name="MenuOffset">The menu it opens, or null when the conversation is over.</param>
/// <param name="Conditions">What has to hold for it to end there; empty for always.</param>
internal sealed record RedguardTalkEnd(int? MenuOffset, IReadOnlyList<string> Conditions);

/// <summary>Whose script is read for conversations, and what its words stand for.</summary>
/// <param name="Map">The map's name.</param>
/// <param name="Actor">The object's label.</param>
/// <param name="FindLine">The text database's entry of a tag, or null.</param>
/// <param name="Items">The items' names by number.</param>
/// <param name="NameObject">The label of the object a script names.</param>
internal sealed record RedguardTalkSource(string Map, string Actor, Func<string, RedguardRtxEntry?> FindLine,
    IReadOnlyDictionary<int, string> Items, Func<string, string> NameObject);

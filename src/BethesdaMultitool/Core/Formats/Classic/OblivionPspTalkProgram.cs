namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The Oblivion PSP boot programs whose conversation and quest code was read (docs/formats/reference/oblivion-psp.md,
///     the conversation and quest records): 2006-11-21, 2007-1-31 and 2007-4-27. The resources the records come from are
///     little-endian; this names a program only.
/// </summary>
internal enum OblivionPspTalkProgram
{
    /// <summary>A build whose program was not read for conversations and quests, or no known build.</summary>
    None,

    /// <summary>The 2006-11-21 program (conversation family H28, quest family H10Quest236).</summary>
    November21,

    /// <summary>The 2007-1-31 program (conversation family H1C, quest family H10Quest248).</summary>
    January31,

    /// <summary>The 2007-4-27 program (conversation family H24, quest family H14).</summary>
    April27
}

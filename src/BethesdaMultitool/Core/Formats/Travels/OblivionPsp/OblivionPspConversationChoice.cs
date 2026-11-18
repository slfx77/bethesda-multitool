namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Choice record of an Oblivion PSP conversation (little-endian): what the player may answer, by string key, with
///     its target, its Actions and, in H24, its owner and its tag. "Choice", "target" and "tag" are the layout study's
///     words; "choice" is also the data's own (the id names begin <c>Choice_</c>).
/// </summary>
/// <remarks>
///     <para>
///         Measured (the conversation layout study of 2026-11-17; docs/formats/reference/oblivion-psp.md): the target is
///         255 on one Choice per later build and a State number on every other H1C and H24 Choice; the H24 owner pointer
///         names the Choice's own conversation on all 215 Choices of 2007-4-27; the H28 word at +0x90 is 1 on all 170
///         Choices of 2006-11-21.
///     </para>
///     <para>
///         Read by both readers of the program reading: in 2007-1-31 and 2007-4-27 the target is a State NUMBER and moves
///         the talk at once (rule 3), and a target of 255 ends the talk and applies next (rule 4); in 2006-11-21 it is the
///         INDEX of a State in the conversation's stored order (rule 5), and 255 closes the talk without next (rule 4).
///         Not read for 2007-1-11 and 2007-2-1. The model keeps the stored byte;
///         <see cref="OblivionPspConversationResource.StatesNamedByChoice" /> applies the family's rule.
///     </para>
/// </remarks>
/// <param name="IndexInGroup">The Choice's index in its group.</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Key">The string key (H28, H1C +0x00; H24 +0x04).</param>
/// <param name="IdName">The id name (H28, H1C +0x04; H24 +0x08): the bytes before the first 0x00 of its 32, Latin-1.</param>
/// <param name="Target">The target byte (H28 +0x8C, H1C +0x88, H24 +0x4D), 255 included.</param>
/// <param name="Tag">The tag at +0x2D (H24; empty kept); null where no tag is stored.</param>
/// <param name="OwnerConversationIndex">The index of the Conversation the pointer at +0x00 names (H24); null elsewhere or when null.</param>
/// <param name="ElementNumber">The element number (H1C +0x89, H24 +0x4E); null in H28.</param>
/// <param name="Status">The two status bits of the element; null where the family has none.</param>
/// <param name="InlineText">The text at +0x48 (H28, H1C), empty kept; null in H24.</param>
/// <param name="InlineSecondText">The text at +0x68 (H28, H1C), empty kept; null in H24.</param>
/// <param name="WordAt90">The u32 at +0x90 (H28; 1 in retail, meaning not read); null elsewhere.</param>
/// <param name="Actions">H24: its Action records (pointer +0x28, count +0x2C); H28, H1C: one inline Action exactly when the inline text is not empty.</param>
/// <param name="Unknown">The 36-byte zero run at +0x24 (H28, H1C) and the u32 at +0x88 (H28), by place.</param>
internal sealed record OblivionPspConversationChoice(
    int IndexInGroup,
    int BlockOffset,
    uint Key,
    string IdName,
    byte Target,
    string? Tag,
    int? OwnerConversationIndex,
    byte? ElementNumber,
    byte? Status,
    string? InlineText,
    string? InlineSecondText,
    uint? WordAt90,
    IReadOnlyList<OblivionPspConversationAction> Actions,
    IReadOnlyList<OblivionPspRawField> Unknown)
{
    /// <summary>
    ///     The text the tag is filed under: the text after the tag's first space, with the spaces and tabs right after
    ///     that space skipped; null for a tag without a space and where no tag is stored. Rule 11 (Read by both, for
    ///     2007-4-27, the one build whose data stores tags): the conversation manager files every Choice whose tag has a
    ///     space under this text, and the first word of the tag is not checked.
    /// </summary>
    public string? FiledTag => FileTag(Tag);

    private static string? FileTag(string? tag)
    {
        if (tag is null)
        {
            return null;
        }

        var space = tag.IndexOf(' ');
        if (space < 0)
        {
            return null;
        }

        var start = space + 1;
        while (start < tag.Length && (tag[start] == ' ' || tag[start] == '\t'))
        {
            start++;
        }

        return tag[start..];
    }
}

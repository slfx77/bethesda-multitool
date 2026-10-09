using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     How one Battlespire texture stem was looked up in BSI.BSA (<see cref="BattlespireBsiLookup" />): the stem, the entry
///     that answered and the rule that found it. Every lookup path keeps it, so a prefix match or an unresolved stem is
///     never silent.
/// </summary>
/// <param name="Stem">The decoded stem, lower case (<c>strut0</c>).</param>
/// <param name="EntryName">The entry that answered, as the directory spells it (<c>STRUT01.BSI</c>), or null when none did.</param>
/// <param name="Match">Which rule answered.</param>
internal sealed record BattlespireTextureLookup(string Stem, string? EntryName, BattlespireBsiMatch Match)
{
    /// <summary>The findfirst pattern GAME.EXE asks BSI.BSA for (<c>STRUT0*.BSI</c>).</summary>
    public string Pattern => BattlespireBsiLookup.PatternFor(Stem);

    /// <summary>The rule's label in a document row: <c>exact</c>, <c>prefix</c>, <c>unresolved</c> or <c>exact-name-only</c>.</summary>
    public string MatchLabel => Match switch
    {
        BattlespireBsiMatch.Exact => "exact",
        BattlespireBsiMatch.Prefix => "prefix",
        BattlespireBsiMatch.Unresolved => "unresolved",
        _ => "exact-name-only"
    };

    /// <summary>One line of evidence naming the stem, the pattern, the entry and the rule.</summary>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        return Match switch
        {
            BattlespireBsiMatch.Exact => string.Create(culture,
                $"{Stem}: {Pattern} -> {EntryName} (exact: the first BSI.BSA entry the pattern matches is the stem's own name)"),
            BattlespireBsiMatch.Prefix => string.Create(culture,
                $"{Stem}: {Pattern} -> {EntryName} (prefix: the first BSI.BSA entry the pattern matches, in directory " +
                $"order, is a longer name)"),
            BattlespireBsiMatch.Unresolved => string.Create(culture,
                $"{Stem}: {Pattern} matches no BSI.BSA entry, so GAME.EXE draws it as the solid fill word " +
                $"0x{BattlespireTextureName.UnresolvedFillWord:X4} (white)"),
            _ => string.Create(culture,
                $"{Stem}: {EntryName} by exact name only (the companion source answers no findfirst pattern, so " +
                $"GAME.EXE's first-match rule was not applied)")
        };
    }
}

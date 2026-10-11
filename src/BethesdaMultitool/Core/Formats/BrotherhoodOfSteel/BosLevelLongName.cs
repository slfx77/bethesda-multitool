namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Finds a level's LONG name (<c>CRATER_1</c>, <c>CARB_1a</c>) from content, without the executable's level table
///     (docs/formats/bos-level-worlds.md 1.5, 1.6). The long name keys the level record and names the texture pack, and
///     it often differs from the directory code (<c>CRTR_1</c>, <c>CRB_1A</c>).
///     <para>
///         ⚑ THE ACCEPTANCE TEST, two independent hashes over the same string (spec 1.6): a candidate is the long name
///         when its <see cref="BosNameHash" /> (UTF-16, case-sensitive) equals the level record's key AND the
///         <see cref="BosAssetHash" /> of its lower-cased form plus <c>.tex</c> is a section tag of the level's
///         <c>_T</c> clump. A false accept needs a 32-bit collision on each.
///     </para>
///     <para>
///         ⚑ Candidates, in order (measured 2026-10-11, scripts/census_long_names.py): the stems of the <c>_T</c>
///         clump's own authoring strings (<c>bar.vat</c>, <c>ets/levels/CARB_1a/CARB_1a.vat</c>), which verify on 54 of
///         54 PS2 and 53 of 53 Xbox levels as written; then their upper-case forms; then the stems of
///         <see cref="BosKnownAssetNames" />'s <c>.tex</c>, <c>.hsh</c> and <c>.vat</c> names, as written and upper case
///         (45 levels on each disc); then the directory code as written, upper case and lower case.
///         ⛔ Control: the directory code ALONE verifies on only 9 of 54 PS2 levels and 14 of 53 Xbox levels (the Xbox
///         spells some directories in the long name's own mixed case, <c>LAB_1b</c>, <c>t_gaz</c>), so the code is not
///         the long name and the other sources are needed.
///     </para>
/// </summary>
internal static class BosLevelLongName
{
    /// <summary>The extension the texture pack's tag is hashed with.</summary>
    public const string PackExtension = ".tex";

    private static readonly Lazy<IReadOnlyList<string>> KnownStems = new(BuildKnownStems);

    /// <summary>True when <paramref name="candidate" /> passes both hashes against the record key and the <c>_T</c> clump.</summary>
    public static bool IsLongName(string candidate, uint levelKey, BosClumpFile textureClump)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(textureClump);
        return candidate.Length > 0 &&
               BosNameHash.Compute(candidate) == levelKey &&
               textureClump.TryFind(PackKey(candidate), out _);
    }

    /// <summary>The asset key of a level's texture pack: the long name lower-cased plus <c>.tex</c>.</summary>
    public static string PackKey(string longName)
    {
        ArgumentNullException.ThrowIfNull(longName);
        return longName.ToLowerInvariant() + PackExtension;
    }

    /// <summary>The candidates in the order <see cref="Resolve" /> tries them, duplicates removed.</summary>
    public static IReadOnlyList<string> Candidates(BosClumpFile textureClump, string code)
    {
        ArgumentNullException.ThrowIfNull(textureClump);
        ArgumentNullException.ThrowIfNull(code);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ordered = new List<string>();
        foreach (var text in textureClump.Strings)
        {
            Add(ordered, seen, Stem(text));
        }

        foreach (var text in textureClump.Strings)
        {
            Add(ordered, seen, Stem(text).ToUpperInvariant());
        }

        foreach (var stem in KnownStems.Value)
        {
            Add(ordered, seen, stem);
            Add(ordered, seen, stem.ToUpperInvariant());
        }

        Add(ordered, seen, code);
        Add(ordered, seen, code.ToUpperInvariant());
        Add(ordered, seen, code.ToLowerInvariant());
        return ordered;
    }

    /// <summary>The first candidate that passes both hashes, or null.</summary>
    public static string? Resolve(uint levelKey, BosClumpFile textureClump, string code)
    {
        foreach (var candidate in Candidates(textureClump, code))
        {
            if (IsLongName(candidate, levelKey, textureClump))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>The file stem of a path: the last <c>/</c> or <c>\</c> segment without its extension.</summary>
    public static string Stem(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var leaf = path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
        var dot = leaf.LastIndexOf('.');
        return dot <= 0 ? leaf : leaf[..dot];
    }

    private static void Add(List<string> ordered, HashSet<string> seen, string candidate)
    {
        if (candidate.Length > 0 && seen.Add(candidate))
        {
            ordered.Add(candidate);
        }
    }

    private static List<string> BuildKnownStems()
    {
        var stems = new List<string>();
        foreach (var name in BosKnownAssetNames.Names)
        {
            if (name.EndsWith(".tex", StringComparison.Ordinal) || name.EndsWith(".hsh", StringComparison.Ordinal) ||
                name.EndsWith(".vat", StringComparison.Ordinal))
            {
                stems.Add(Stem(name));
            }
        }

        return stems;
    }
}

using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The words of a model's placement count (<see cref="DaggerfallModelPlacement" />), shared by the Explore &gt;
///     Assets preview and <c>classic mesh info</c>: one short line, then the detail lines (counts by kind, a few
///     blocks, what was not searched). The line claims no more than the count shows: "by the game's blocks", never
///     "unused".
/// </summary>
internal static class DaggerfallModelPlacementText
{
    /// <summary>The line of a model no block places.</summary>
    internal const string NeverKey = "ModelPlacement_Never";

    /// <summary>The line of a model held only in dungeon lists the game never loads; {0} the records.</summary>
    internal const string NeverLoadedOnlyKey = "ModelPlacement_NeverLoadedOnly";

    /// <summary>The line of a model placed once; {0} its kind.</summary>
    internal const string PlacedOnceKey = "ModelPlacement_PlacedOnce";

    /// <summary>The line of a placed model; {0} the placements, {1} the kinds.</summary>
    internal const string PlacedKey = "ModelPlacement_Placed";

    /// <summary>One kind with its count inside the line; {0} the kind, {1} the count.</summary>
    internal const string KindCountKey = "ModelPlacement_KindCount";

    /// <summary>Town and wilderness blocks, outside.</summary>
    internal const string OutsideKey = "ModelPlacement_KindOutside";

    /// <summary>Building interiors.</summary>
    internal const string InteriorKey = "ModelPlacement_KindInterior";

    /// <summary>Dungeons.</summary>
    internal const string DungeonKey = "ModelPlacement_KindDungeon";

    /// <summary>The detail's counts by kind; {0} outside, {1} interiors, {2} dungeons.</summary>
    internal const string DetailKindsKey = "ModelPlacement_DetailKinds";

    /// <summary>The detail's records in lists the game never loads; {0} the records.</summary>
    internal const string DetailNeverLoadedKey = "ModelPlacement_DetailNeverLoaded";

    /// <summary>The detail's blocks; {0} how many, {1} the first few names.</summary>
    internal const string DetailBlocksKey = "ModelPlacement_DetailBlocks";

    /// <summary>The detail's statement of what was counted and what was not searched.</summary>
    internal const string DetailLimitKey = "ModelPlacement_DetailLimit";

    /// <summary>The detail line of a model FALL.EXE's code also loads by number.</summary>
    internal const string DetailProgramLoadKey = "ModelPlacement_DetailProgramLoad";

    /// <summary>How many block names the detail lists.</summary>
    internal const int ShownBlocks = 3;

    /// <summary>
    ///     The models FALL.EXE's code loads by number, as both readings of 2026-11-18 measured it (DF-MODEL-21818,
    ///     where/ANSWER.md section 1 and where-verify/VERIFY.md section 2): of the 12 callers of the load-by-number
    ///     helper 0x8523E (id = eax x 100 + edx), two pass constants, eax = 0x19F with edx = 6 and 8 (calls at 0x6B9CA
    ///     and 0x6BA21): 41506 and 41508. No other id is listed here: no reading establishes another.
    /// </summary>
    internal static IReadOnlyList<uint> ProgramLoadedModels { get; } = [41506, 41508];

    /// <summary>Every key this class reads, for the resource test.</summary>
    internal static IReadOnlyList<string> Keys { get; } =
    [
        NeverKey, NeverLoadedOnlyKey, PlacedOnceKey, PlacedKey, KindCountKey, OutsideKey, InteriorKey, DungeonKey,
        DetailKindsKey, DetailNeverLoadedKey, DetailBlocksKey, DetailLimitKey, DetailProgramLoadKey
    ];

    /// <summary>
    ///     The short line: "Never placed by the game's blocks.", or "Placed by the game's blocks 862 times
    ///     (interiors).", with each kind's count when more than one kind holds the model.
    /// </summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="placement">The model's counts.</param>
    /// <returns>The line.</returns>
    internal static string Line(IStringCatalog catalog, DaggerfallModelPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(placement);
        if (placement.Total == 0)
        {
            return placement.NeverLoaded == 0
                ? catalog.GetString(NeverKey)
                : catalog.Format(NeverLoadedOnlyKey, placement.NeverLoaded);
        }

        var kinds = new List<(string Key, int Count)>(3);
        AddKind(kinds, OutsideKey, placement.Outside);
        AddKind(kinds, InteriorKey, placement.Interior);
        AddKind(kinds, DungeonKey, placement.Dungeon);
        var words = kinds.Count == 1
            ? catalog.GetString(kinds[0].Key)
            : string.Join(", ",
                kinds.Select(kind => catalog.Format(KindCountKey, catalog.GetString(kind.Key), kind.Count)));
        return placement.Total == 1
            ? catalog.Format(PlacedOnceKey, words)
            : catalog.Format(PlacedKey, placement.Total, words);
    }

    /// <summary>
    ///     The detail lines: the counts by kind (a placed model only), the records in lists the game never loads (when
    ///     any), the blocks that hold the model (when any, at most <see cref="ShownBlocks" /> named), that FALL.EXE's
    ///     code also loads it by number (<see cref="ProgramLoadedModels" /> only), then what was counted and what was
    ///     not searched.
    /// </summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="placement">The model's counts.</param>
    /// <returns>The lines, in order.</returns>
    internal static IReadOnlyList<string> DetailLines(IStringCatalog catalog, DaggerfallModelPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(placement);
        var lines = new List<string>(4);
        if (placement.Total > 0)
        {
            lines.Add(catalog.Format(DetailKindsKey, placement.Outside, placement.Interior, placement.Dungeon));
        }

        if (placement.NeverLoaded > 0)
        {
            lines.Add(catalog.Format(DetailNeverLoadedKey, placement.NeverLoaded));
        }

        if (placement.Blocks.Count > 0)
        {
            lines.Add(catalog.Format(DetailBlocksKey, placement.Blocks.Count,
                string.Join(", ", placement.Blocks.Take(ShownBlocks))));
        }

        if (ProgramLoadedModels.Contains(placement.ModelId))
        {
            lines.Add(catalog.GetString(DetailProgramLoadKey));
        }

        lines.Add(catalog.GetString(DetailLimitKey));
        return lines;
    }

    /// <summary>The detail lines as one text, one line each.</summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="placement">The model's counts.</param>
    /// <returns>The text.</returns>
    internal static string Detail(IStringCatalog catalog, DaggerfallModelPlacement placement)
    {
        return string.Join(Environment.NewLine, DetailLines(catalog, placement));
    }

    private static void AddKind(List<(string Key, int Count)> kinds, string key, int count)
    {
        if (count > 0)
        {
            kinds.Add((key, count));
        }
    }
}

using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Core.Worlds.Fallout;
using BethesdaMultitool.Core.Worlds.OblivionMobile;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Core.Worlds.Tactics;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     Measures how a world adapter's asset mapping (<see cref="ClassicWorldSource.EntryForAsset" />) covers its catalog,
///     for the assets preview rework's measurement over the corpus (design 11.2): precision, every entry an exact adapter
///     names for a leaf is listed (<see cref="UnlistedIds" />); recall, every top-level catalog entry that stands for a file
///     is named by some leaf of the Assets tree (<see cref="Check" />).
/// </summary>
/// <remarks>
///     <para>
///         The file-backed forms are the identities an adapter's mapping can name: <c>arena/mif/NAME</c>,
///         <c>arena/rmd/NAME</c>, <c>battlespire/level/STEM</c>, <c>bos/level/DIR</c>, <c>daggerfall/world</c>,
///         <c>daggerfall/region/N</c>, <c>fallout/map/STEM</c>, <c>oblivion-mobile/level/STEM</c>,
///         <c>oblivion-psp/zone/NAME</c>, <c>redguard/map/STEM</c>, <c>shadowkey/zone/STEM</c>,
///         <c>tactics/mission/PATH</c> and <c>travels/dungeons</c>. Only top-level entries (no parent) of those forms are
///         checked.
///     </para>
///     <para>
///         Excluded, and counted by form: the entries no file stands for by itself. Arena's MIF levels
///         (<c>arena/mif/NAME/Lnn</c>, under their map), Fallout's elevations (<c>fallout/map/STEM/elevation/N</c>),
///         Battlespire's LEVELS.TXT rows (<c>battlespire/levels-txt/LINE</c>) and its later levels of a name
///         (<c>battlespire/level/STEM~K</c>: the tree shows one leaf per name, which opens the first), Fallout Tactics' shadowed
///         copies (<c>tactics/mission/PATH@LAYER</c>, hidden by the winning copy), Redguard's worlds
///         (<c>redguard/world/N</c>), the Travels dungeons (<c>travels/dungeon/ID</c>), Daggerfall's locations and any other
///         nested entry. Every other top-level entry (a generated city, an archive that does not open, a Van Buren
///         level, which is several members of Maps.grp) is no file's and is only counted.
///     </para>
///     <para>
///         A top-level file-backed entry no leaf names fails, unless the caller expects it. On an image or JAR install whose
///         tree shows the archive its map files hide in as one opaque leaf (Arena's levels in GLOBAL.BSA on the CD, every
///         Oblivion PSP zone on a UMD, Dawnstar's tables in its JAR), <see cref="MissesHiddenFrom" /> expects a miss entry
///         by entry: only an entry whose own file is no leaf of the tree, so a file the tree does show still fails.
///     </para>
/// </remarks>
internal static class ClassicWorldAssetRecall
{
    /// <summary>The excluded form of Arena's MIF levels.</summary>
    internal const string ArenaMifLevel = "Arena MIF level";

    /// <summary>The excluded form of Battlespire's LEVELS.TXT rows.</summary>
    internal const string BattlespireLevelsTxtRow = "Battlespire LEVELS.TXT row";

    /// <summary>The excluded form of a Battlespire level whose name an earlier level already has.</summary>
    internal const string BattlespireLaterLevel = "Battlespire later level of a name";

    /// <summary>The excluded form of Daggerfall's locations, exteriors and dungeons.</summary>
    internal const string DaggerfallLocation = "Daggerfall location";

    /// <summary>The excluded form of Fallout's map elevations.</summary>
    internal const string FalloutElevation = "Fallout elevation";

    /// <summary>The excluded form of Redguard's WORLD.INI worlds.</summary>
    internal const string RedguardWorld = "Redguard world";

    /// <summary>The excluded form of Fallout Tactics' shadowed mission copies.</summary>
    internal const string TacticsShadowedCopy = "Tactics shadowed copy";

    /// <summary>The excluded form of the Travels dungeons.</summary>
    internal const string TravelsDungeon = "Travels dungeon";

    /// <summary>The excluded form of any other entry nested under another.</summary>
    internal const string OtherChild = "Other nested entry";

    /// <summary>The top-level identities that stand for a file whole.</summary>
    private static readonly string[] FileBackedIds = [DaggerfallWorldIds.World, TravelsWorldIds.Layout];

    /// <summary>The prefixes of the identities that stand for one file each.</summary>
    private static readonly string[] FileBackedPrefixes =
    [
        ArenaWorldIds.MifPrefix, ArenaWorldIds.RmdPrefix, BattlespireWorldIds.LevelPrefix, BosLevelWorldIds.LevelPrefix,
        DaggerfallWorldIds.RegionPrefix, FalloutWorldIds.MapPrefix, OblivionMobileWorldIds.LevelPrefix,
        OblivionPspWorldIds.ZonePrefix, RedguardWorldIds.MapPrefix, ShadowkeyWorldIds.ZonePrefix,
        TacticsWorldIds.MissionPrefix
    ];

    /// <summary>
    ///     Recall over one input's catalog: each top-level file-backed entry is recalled when a leaf names it, else expected
    ///     or failed; child forms are counted, never checked.
    /// </summary>
    /// <param name="catalog">The source's catalog.</param>
    /// <param name="producedIds">Every entry identity a leaf of the input's Assets tree maps to.</param>
    /// <param name="isExpectedMiss">
    ///     Whether an entry no leaf names is expected to have none (its file is inside an opaque nested archive).
    /// </param>
    /// <returns>The measurement.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static Result Check(WorldCatalog catalog, IReadOnlyCollection<string> producedIds,
        Func<WorldEntry, bool> isExpectedMiss)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(producedIds);
        ArgumentNullException.ThrowIfNull(isExpectedMiss);
        var produced = producedIds as IReadOnlySet<string> ?? new HashSet<string>(producedIds, StringComparer.Ordinal);
        var failures = new List<string>();
        var expected = new List<string>();
        var excluded = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var recalled = 0;
        var other = 0;
        var topLevel = 0;
        foreach (var entry in catalog.Entries)
        {
            if (entry.ParentId is null)
            {
                topLevel++;
            }

            if (ChildForm(entry) is { } form)
            {
                excluded[form] = excluded.GetValueOrDefault(form) + 1;
            }
            else if (!IsFileBackedForm(entry.Id))
            {
                other++;
            }
            else if (produced.Contains(entry.Id))
            {
                recalled++;
            }
            else if (isExpectedMiss(entry))
            {
                expected.Add(entry.Id);
            }
            else
            {
                failures.Add(entry.Id);
            }
        }

        return new Result(recalled, failures, expected, excluded, other, topLevel, catalog.Entries.Count - topLevel);
    }

    /// <summary>
    ///     The expected-miss rule of an image or JAR install whose tree shows the archive its map files hide in as one leaf,
    ///     decided entry by entry: a missed entry is expected only when its file can sit in such an archive
    ///     (<see cref="NestedFileNames" />) and no leaf of the tree carries one of its names. A file the tree does show, which
    ///     only a broken mapping can miss, still fails.
    /// </summary>
    /// <param name="leafNames">The names of the tree's leaves, compared without case.</param>
    /// <returns>The rule, for <see cref="Check" />.</returns>
    /// <exception cref="ArgumentNullException">The names are null.</exception>
    internal static Func<WorldEntry, bool> MissesHiddenFrom(IEnumerable<string> leafNames)
    {
        ArgumentNullException.ThrowIfNull(leafNames);
        var shown = new HashSet<string>(leafNames, StringComparer.OrdinalIgnoreCase);
        return entry => NestedFileNames(entry.Id) is { Length: > 0 } names && !names.Any(shown.Contains);
    }

    /// <summary>The precision half: the identities a leaf names that the catalog does not list, in order, once each.</summary>
    /// <param name="catalog">The source's catalog.</param>
    /// <param name="producedIds">Every entry identity a leaf of the input's Assets tree maps to.</param>
    /// <returns>The unlisted identities; empty when the mapping is exact on this input.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static IReadOnlyList<string> UnlistedIds(WorldCatalog catalog, IEnumerable<string> producedIds)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(producedIds);
        return [.. producedIds.Distinct(StringComparer.Ordinal).Where(id => !catalog.TryGetEntry(id, out _))];
    }

    /// <summary>The excluded child form an entry has, or null for a top-level entry of no excluded form.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The form's name (one of this class's constants), or null.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    internal static string? ChildForm(WorldEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var id = entry.Id;
        if (id.StartsWith(ArenaWorldIds.MifPrefix, StringComparison.Ordinal) &&
            id.IndexOf('/', ArenaWorldIds.MifPrefix.Length) >= 0)
        {
            return ArenaMifLevel;
        }

        if (id.StartsWith(TacticsWorldIds.MissionPrefix, StringComparison.Ordinal) && id.Contains('@'))
        {
            return TacticsShadowedCopy;
        }

        if (id.StartsWith(FalloutWorldIds.MapPrefix, StringComparison.Ordinal) &&
            id.Contains(FalloutWorldIds.ElevationInfix, StringComparison.Ordinal))
        {
            return FalloutElevation;
        }

        // A later level of a name carries the repeat mark (BattlespireWorldIds.Level's '~').
        if (id.StartsWith(BattlespireWorldIds.LevelPrefix, StringComparison.Ordinal) && id.Contains('~'))
        {
            return BattlespireLaterLevel;
        }

        return PrefixChildForm(id) ?? (entry.ParentId is null ? null : OtherChild);
    }

    /// <summary>Whether an identity has a file-backed form (it may still be a child form; see <see cref="ChildForm" />).</summary>
    /// <param name="id">The entry identity.</param>
    /// <returns>True for one of the file-backed forms.</returns>
    internal static bool IsFileBackedForm(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return FileBackedIds.Contains(id, StringComparer.Ordinal) ||
               FileBackedPrefixes.Any(prefix => id.Length > prefix.Length &&
                                                id.StartsWith(prefix, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The names the file of an entry can carry when it may sit inside an archive an image or JAR install's tree shows as
    ///     one leaf: an Arena map's own file (<c>arena/mif/NAME.MIF</c>, <c>arena/rmd/NAME.RMD</c>), an Oblivion PSP zone's
    ///     pack member and its June 2006 loose dictionary (<c>oblivion-psp/zone/NAME</c>: <c>NAME</c> and <c>NAME.txd</c>),
    ///     and the Travels tables the layout maps from (<c>travels/dungeons</c>: <c>geomin.dat</c> and
    ///     <c>dungnamesin.dat</c>). Empty for every other identity, a child form included, whose miss is never expected.
    /// </summary>
    /// <param name="id">The entry identity.</param>
    /// <returns>The file names, compared without case.</returns>
    /// <exception cref="ArgumentNullException">The identity is null.</exception>
    internal static string[] NestedFileNames(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (string.Equals(id, TravelsWorldIds.Layout, StringComparison.Ordinal))
        {
            return [TravelsRecordSynthesizer.DungeonFile, TravelsRecordSynthesizer.DungeonNameFile];
        }

        if ((NameAfter(id, ArenaWorldIds.MifPrefix) ?? NameAfter(id, ArenaWorldIds.RmdPrefix)) is { } mapFile)
        {
            return [mapFile];
        }

        if (NameAfter(id, OblivionPspWorldIds.ZonePrefix) is { } zone)
        {
            return [zone, zone + OblivionPspWorldInstall.DictionaryExtension];
        }

        return [];
    }

    /// <summary>The child forms told apart by their prefix alone.</summary>
    /// <param name="id">The entry identity.</param>
    /// <returns>The form's name, or null.</returns>
    private static string? PrefixChildForm(string id)
    {
        if (id.StartsWith(BattlespireWorldIds.RowPrefix, StringComparison.Ordinal))
        {
            return BattlespireLevelsTxtRow;
        }

        if (id.StartsWith(RedguardWorldIds.WorldPrefix, StringComparison.Ordinal))
        {
            return RedguardWorld;
        }

        if (id.StartsWith(TravelsWorldIds.MapPrefix, StringComparison.Ordinal))
        {
            return TravelsDungeon;
        }

        return id.StartsWith(DaggerfallWorldIds.LocationPrefix, StringComparison.Ordinal) ? DaggerfallLocation : null;
    }

    /// <summary>The one path segment after a prefix, or null for an identity of another form or a nested one.</summary>
    /// <param name="id">The entry identity.</param>
    /// <param name="prefix">The form's prefix.</param>
    /// <returns>The segment, or null.</returns>
    private static string? NameAfter(string id, string prefix)
    {
        return id.Length > prefix.Length && id.StartsWith(prefix, StringComparison.Ordinal) &&
               id.IndexOf('/', prefix.Length) < 0
            ? id[prefix.Length..]
            : null;
    }

    /// <summary>One input's recall measurement.</summary>
    /// <param name="Recalled">The top-level file-backed entries some leaf names.</param>
    /// <param name="Failures">The top-level file-backed entries no leaf names and none was expected to.</param>
    /// <param name="ExpectedMisses">The top-level file-backed entries no leaf names, inside an opaque nested archive.</param>
    /// <param name="ExcludedChildForms">The entries of each excluded child form.</param>
    /// <param name="OtherEntries">The entries of no file-backed form (generated places, archives that do not open).</param>
    /// <param name="TopLevelEntries">The catalog's entries without a parent.</param>
    /// <param name="ChildEntries">The catalog's entries with a parent.</param>
    internal sealed record Result(
        int Recalled,
        IReadOnlyList<string> Failures,
        IReadOnlyList<string> ExpectedMisses,
        IReadOnlyDictionary<string, int> ExcludedChildForms,
        int OtherEntries,
        int TopLevelEntries,
        int ChildEntries)
    {
        /// <summary>Whether recall holds: no top-level file-backed entry is missed unexpectedly.</summary>
        internal bool Passed => Failures.Count == 0;
    }
}

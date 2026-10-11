using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the level locator, the level record and the world reader over every level
///     of both discs (implementation plan S1): the PS2 build tree and the Xbox extracted tree. Every figure was measured
///     beforehand by the census scripts staged with this slice (scripts/census_long_names.py, census_worlds.py,
///     census_pack_and_record.py, census_platform.py, census_regions_mirror.py), never read back from the code under test.
///     Each disc is swept once and the figures asserted together, so one run reports them all.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelRetailTests
{
    [Fact]
    public void Ps2Build_EveryLevelLoadsVerifiesItsLongNameAndHasACleanWorld()
    {
        var root = RequirePs2Build();
        var sweep = LevelSweep.Run(new BosLevelLocator(root), root, BosPlatform.Xbox);

        // ⚑ 54 level directories (C1 21, C2 10, C3 22, T 1); every one loads, as the PS2, from content.
        Assert.Equal("54 levels: C1 21, C2 10, C3 22, T 1", sweep.Census);
        Assert.Equal(54, sweep.Loaded);
        Assert.Empty(sweep.Refused);
        Assert.Equal(54, sweep.Platforms[BosPlatform.Ps2]);

        // ⚑ The long name verifies by BOTH hashes on every level, and the pack is the section it names. The
        // cell-table fallback names the same section on every level, uniquely.
        Assert.Equal(54, sweep.LongNamesVerified);
        Assert.Equal(54, sweep.PackByLongName);
        Assert.Equal(54, sweep.CellRuleAgrees);

        // ⛔ Control: the directory code ALONE verifies on only 9 of 54, so it is not the long name.
        Assert.Equal(["BAR", "GARDEN", "LAB_1", "LAB_4", "MILL_1", "MILL_2", "MILL_3", "MILL_4", "PIT"],
            sweep.CodeAlone);

        // Slots 0 (world) and 1 (placements) resolve in <code>.CLP on every level; nothing else needed reporting.
        Assert.Equal(54, sweep.WorldAndPlacementsInLevelClump);
        Assert.Equal(0, sweep.Diagnostics);

        AssertWorlds(sweep, "81291 elements, 1078 water, 20173 splits",
            "0 overlaps, 9787 gaps, 0 not zero, 54 ending at the section end", BosWorldCensusKinds.Ps2Order);

        // ⚑ The record's tail names class-2 or class-3 records of the same .DDF: 198 entries over 36 levels.
        Assert.Equal("198 tail entries over 36 levels, 198 naming class 2 or 3", sweep.Tail);

        // ⛔ Control for the console: every PS2 world read as Xbox is refused (its packets open with NOPs, which read
        // as zero vertices).
        Assert.Equal(54, sweep.OtherConsoleRefused);
        Assert.Equal(0, sweep.OtherConsoleWithNonZeroGaps);
    }

    [Fact]
    public void XboxTree_EveryLevelButLab2bLoadsAndLab2bIsRefusedForItsMissingWorld()
    {
        var root = RequireXboxTree();
        var sweep = LevelSweep.Run(new BosLevelLocator(root), root, BosPlatform.Ps2);

        Assert.Equal("54 levels: C1 21, C2 10, C3 22, T 1", sweep.Census);
        Assert.Equal(53, sweep.Loaded);
        var refused = Assert.Single(sweep.Refused);
        Assert.Equal("LAB_2b", refused.Key);
        Assert.Contains("the Xbox disc ships no world for LAB_2b", refused.Value, StringComparison.Ordinal);
        Assert.Equal(53, sweep.Platforms[BosPlatform.Xbox]);

        Assert.Equal(53, sweep.LongNamesVerified);
        Assert.Equal(53, sweep.PackByLongName);
        Assert.Equal(53, sweep.CellRuleAgrees);

        // ⛔ Control: 14 of 53, more than the PS2's 9 only because the Xbox spells some level directories in the long
        // name's own mixed case (LAB_1b, t_gaz).
        Assert.Equal(
            ["BAR", "GARDEN", "LAB_1", "LAB_1b", "LAB_2a", "LAB_3a", "LAB_3b", "LAB_4", "MILL_1", "MILL_2", "MILL_3",
                "MILL_4", "PIT", "t_gaz"],
            sweep.CodeAlone);

        Assert.Equal(53, sweep.WorldAndPlacementsInLevelClump);
        Assert.Equal(0, sweep.Diagnostics);

        AssertWorlds(sweep, "78167 elements, 1061 water, 19264 splits",
            "0 overlaps, 10334 gaps, 0 not zero, 53 ending at the section end", BosWorldCensusKinds.XboxOrder);
        Assert.Equal("198 tail entries over 36 levels, 198 naming class 2 or 3", sweep.Tail);

        // ⛔ Control for the console: every Xbox world read as PS2 parses (a mesh record fits a one-qword packet) but
        // leaves its vertex and index buffers outside every region, so its census shows non-zero gaps.
        Assert.Equal(0, sweep.OtherConsoleRefused);
        Assert.Equal(53, sweep.OtherConsoleWithNonZeroGaps);
    }

    [Fact]
    public void AllDdf_IsAMasterTableAndNotALevelOnBothDiscs()
    {
        foreach (var (root, master) in new[] { (RequirePs2Build(), "DATA/ALL.DDF"), (RequireXboxTree(), "resx/all.ddf") })
        {
            var bytes = File.ReadAllBytes(Path.Combine(root, master));

            Assert.False(BosLevelLocator.TryReadLevelRecord(bytes, master, out _, out var reason));
            Assert.Contains("master table, not a level (85 level records", reason, StringComparison.Ordinal);

            // It is not listed as a level either: it sits in the data root, not in a level directory.
            Assert.DoesNotContain(new BosLevelLocator(root).Levels,
                l => l.DataFilePath.EndsWith("all.ddf", StringComparison.OrdinalIgnoreCase));
        }
    }

    private static void AssertWorlds(LevelSweep sweep, string counts, string census, string order)
    {
        Assert.Equal(counts, sweep.WorldCounts);

        // ⚑ Every element sits in exactly one kd leaf; the nodes tile their extent.
        Assert.Equal(sweep.Elements, sweep.ElementsInOneLeaf);
        Assert.Equal(sweep.Loaded, sweep.KdTreesTiling);

        // ⚑ The bound rule, the tightness and the bit-14 rule hold on every split.
        Assert.Equal(sweep.Splits, sweep.SplitsHoldingBounds);
        Assert.Equal(sweep.Splits, sweep.SplitsTight);
        Assert.Equal(sweep.Splits, sweep.SplitsWaterBitAgreeing);

        // ⛔ Control: testing the first child's bound against the child's MINIMUM fails on every split.
        Assert.Equal(0, sweep.SplitsHoldingTheRival);

        // ⚑ No overlap and only zero gaps, in the spec's region order on every world.
        Assert.Equal(census, sweep.RegionCensus);
        Assert.Equal([order], sweep.Orders);
    }

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(build, "DATA")),
            RealAssetPaths.SkipMessage("the PS2 build's DATA tree"));
        return build;
    }

    private static string RequireXboxTree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(extracted, "resx")),
            RealAssetPaths.SkipMessage("the Xbox disc's resx tree"));
        return extracted;
    }

    /// <summary>One pass over every level of a tree, loading each once and keeping only counts.</summary>
    private sealed class LevelSweep
    {
        public Dictionary<string, string> Refused { get; } = new(StringComparer.Ordinal);
        public Dictionary<BosPlatform, int> Platforms { get; } = new() { [BosPlatform.Ps2] = 0, [BosPlatform.Xbox] = 0 };
        public List<string> CodeAlone { get; } = [];
        public SortedSet<string> Orders { get; } = new(StringComparer.Ordinal);
        public string Census { get; private set; } = string.Empty;
        public int Loaded { get; private set; }
        public int LongNamesVerified { get; private set; }
        public int PackByLongName { get; private set; }
        public int CellRuleAgrees { get; private set; }
        public int WorldAndPlacementsInLevelClump { get; private set; }
        public int Diagnostics { get; private set; }
        public int Elements { get; private set; }
        public int ElementsInOneLeaf { get; private set; }
        public int KdTreesTiling { get; private set; }
        public int Splits { get; private set; }
        public int SplitsHoldingBounds { get; private set; }
        public int SplitsTight { get; private set; }
        public int SplitsWaterBitAgreeing { get; private set; }
        public int SplitsHoldingTheRival { get; private set; }
        public int OtherConsoleRefused { get; private set; }
        public int OtherConsoleWithNonZeroGaps { get; private set; }
        public string WorldCounts { get; private set; } = string.Empty;
        public string RegionCensus { get; private set; } = string.Empty;
        public string Tail { get; private set; } = string.Empty;

        public static LevelSweep Run(BosLevelLocator locator, string root, BosPlatform other)
        {
            var sweep = new LevelSweep();
            var chapters = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var water = 0;
            var overlaps = 0;
            var gaps = 0;
            var nonZero = 0;
            var ends = 0;
            var tailEntries = 0;
            var tailedLevels = 0;
            var tailNamingItems = 0;
            foreach (var directory in locator.Levels)
            {
                var chapter = directory.Chapter.ToUpperInvariant();
                chapters[chapter] = chapters.GetValueOrDefault(chapter) + 1;
                if (!locator.TryLoad(directory, out var level, out var reason))
                {
                    sweep.Refused[directory.Code] = reason;
                    continue;
                }

                sweep.Loaded++;
                sweep.Platforms[level.Platform]++;
                sweep.Diagnostics += level.Diagnostics.Count;
                sweep.CountNames(root, level);
                sweep.CountWorld(level.World);
                water += level.World.Elements.Count(e => e.IsWater);
                overlaps += level.World.Census.Overlaps.Count;
                gaps += level.World.Census.Gaps.Count;
                nonZero += level.World.Census.NonZeroGapCount;
                ends += level.World.Census.EndsAtSectionEnd ? 1 : 0;
                sweep.Orders.Add(BosWorldCensusKinds.Collapse(level.World.Census));

                var levelClump = locator.Resolve($"{directory.DirectoryPath}/{directory.Code}.clp");
                if (level.Slots[BosLevelRecord.WorldSlot].ClumpPath == levelClump &&
                    level.Slots[BosLevelRecord.PlacementSlot].ClumpPath == levelClump)
                {
                    sweep.WorldAndPlacementsInLevelClump++;
                }

                var (entries, naming) = CountTail(Path.Combine(root, directory.DataFilePath), level.Record);
                tailEntries += entries;
                tailNamingItems += naming;
                tailedLevels += entries > 0 ? 1 : 0;

                if (!BosWorldFile.TryParse(level.World.Section, other, "other", out var misread, out _))
                {
                    sweep.OtherConsoleRefused++;
                }
                else if (misread.Census.NonZeroGapCount > 0)
                {
                    sweep.OtherConsoleWithNonZeroGaps++;
                }
            }

            var byChapter = string.Join(", ",
                chapters.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Key} {c.Value}")));
            sweep.Census = string.Create(CultureInfo.InvariantCulture, $"{locator.Levels.Count} levels: {byChapter}");
            sweep.WorldCounts = string.Create(CultureInfo.InvariantCulture,
                $"{sweep.Elements} elements, {water} water, {sweep.Splits} splits");
            sweep.RegionCensus = string.Create(CultureInfo.InvariantCulture,
                $"{overlaps} overlaps, {gaps} gaps, {nonZero} not zero, {ends} ending at the section end");
            sweep.Tail = string.Create(CultureInfo.InvariantCulture,
                $"{tailEntries} tail entries over {tailedLevels} levels, {tailNamingItems} naming class 2 or 3");
            sweep.CodeAlone.Sort(StringComparer.Ordinal);
            return sweep;
        }

        private void CountNames(string root, BosLevel level)
        {
            if (level.TextureClumpPath is null)
            {
                return;
            }

            using var stream = File.OpenRead(Path.Combine(root, level.TextureClumpPath));
            var texture = BosClumpFile.Open(stream, level.TextureClumpPath);
            if (level.LongName is { } longName && BosLevelLongName.IsLongName(longName, level.Record.Key, texture))
            {
                LongNamesVerified++;
            }

            if (level.PackSource == BosLevelPackSource.LongName)
            {
                PackByLongName++;
            }

            if (BosLevelLongName.IsLongName(level.Directory.Code, level.Record.Key, texture))
            {
                CodeAlone.Add(level.Directory.Code);
            }

            var packLength = level.World.PackLengthFromCells();
            var bySize = texture.Sections.Where(s => s.Size == packLength).ToList();
            if (bySize.Count == 1 && level.TexturePack is { } pack && bySize[0] == pack)
            {
                CellRuleAgrees++;
            }
        }

        private void CountWorld(BosWorldFile world)
        {
            Elements += world.Elements.Count;
            var tree = world.KdTree;
            ElementsInOneLeaf += world.Elements.Count - tree.ElementsInNoLeaf - tree.ElementsInSeveralLeaves;
            KdTreesTiling += tree.TilesItsExtent ? 1 : 0;
            foreach (var split in tree.Splits)
            {
                Splits++;
                SplitsHoldingBounds += split.HoldsBounds ? 1 : 0;
                SplitsTight += split.IsTight ? 1 : 0;
                SplitsWaterBitAgreeing += split.WaterBitAgrees ? 1 : 0;
                SplitsHoldingTheRival += split.FirstBoundIsFirstChildMinimum ? 1 : 0;
            }
        }

        /// <summary>The record's tail entries, and how many name exactly one class-2 or class-3 record of its .DDF.</summary>
        private static (int Entries, int Naming) CountTail(string dataFile, BosLevelRecord record)
        {
            var file = BosDataFile.Parse(File.ReadAllBytes(dataFile), dataFile);
            var classes = file.Records.ToLookup(r => r.Hash, r => r.Type);
            var naming = 0;
            foreach (var hash in record.Tail)
            {
                var types = classes[hash].Distinct().ToList();
                if (types.Count == 1 && types[0] is 2 or 3)
                {
                    naming++;
                }
            }

            return (record.Tail.Count, naming);
        }
    }
}

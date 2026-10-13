using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the ground point query (slice S7, <see cref="BosGroundQuery" />) against
///     the stored placement z of every level of both discs, the plan's control for the collision layer. Every figure was
///     measured beforehand by the S7 package's scripts (scratch/scripts/pins.py mirrors the query and these rivals in
///     Python over the retail data, never read back from the code under test). Each disc is swept once.
/// </summary>
/// <remarks>
///     The control: d = z - g, g the query's answer under the placement's x, y, bucketed |d| &lt;= 0.5, &lt;= 8, farther,
///     and no ground, over every placement-list entry (special names, records and the three light names alike, as spec
///     14.4 counts). In IEEE rounding to nearest the query reproduces spec 14.4's 17,774 / 8,198 / 6,974 / 699; in the EE
///     FPU's rounding toward zero, the query's default, 17,873 / 8,202 / 6,930 / 640, and where the two disagree the stored
///     z side with toward zero on 80 of 99 positions against 1. The rival sample cells centred at 4 i and 4 i + 4 (the test
///     reads floor((u - (o - 2)) / 4) from the toward-zero local frame) score lower; 4 i + 4 clearly, 4 i only weakly, and
///     the code read (floor(u x 0.25), 0x001A9508..0x001A9528) is what settles the cell. Where records overlap the query
///     takes the highest; the stored z do not decide that rule (the last-listed match scores higher), the read does.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosGroundQueryRetailTests
{
    /// <summary>⚑ The PS2 disc's 54 levels and 33,645 placements (see the type remarks).</summary>
    [Fact]
    public void Ps2Build_ThePointQueryReproducesThePlacementZDistribution()
    {
        var root = RequirePs2Build();
        var sweep = Sweep.Run(new BosLevelLocator(root), root);

        Assert.Equal((54, 33645), (sweep.Levels, sweep.Placements));
        Assert.Equal((17873, 8202, 6930, 640), sweep.TowardZero.Tuple);
        Assert.Equal((17774, 8198, 6974, 699), sweep.ToNearest.Tuple);

        // ⛔ The arithmetic control: where the modes split, the stored z side with toward zero.
        Assert.Equal((148, 104, 5), sweep.Split);
        Assert.Equal((99, 80, 1), sweep.SplitPositions);

        // ⛔ The rival sample cells.
        Assert.Equal(17737, sweep.Centred0.Near);
        Assert.Equal(17439, sweep.Centred4.Near);
        Assert.Equal((5427, 1323, 1187), sweep.Pair0);
        Assert.Equal((5097, 1181, 747), sweep.Pair4);

        // The overlaps: the stored z at the highest of two or more heights, at a lower one only; the rival rules.
        Assert.Equal((7656, 2783, 1018), sweep.Several);
        Assert.Equal((745, 624, 3072), sweep.SeveralRivals);

        // ⚑ The drawn rule (every drawable record's whole patch, no rectangle or cell list) against the query, both
        // IEEE: they differ under 7 placements, the drawn-extent rule's measured cost.
        Assert.Equal(7, sweep.DrawnDiffers);
    }

    /// <summary>
    ///     ⚑ The Xbox disc's 53 worlds (LAB_2b ships none) and their 33,464 placements: its ground tables are the PS2's, so
    ///     the figures are the PS2's less LAB_2b's.
    /// </summary>
    [Fact]
    public void XboxTree_ThePointQueryReproducesThePlacementZDistribution()
    {
        var root = RequireXboxTree();
        var sweep = Sweep.Run(new BosLevelLocator(root), root);

        Assert.Equal((53, 33464), (sweep.Levels, sweep.Placements));
        Assert.Equal((17796, 8169, 6859, 640), sweep.TowardZero.Tuple);
        Assert.Equal((17697, 8165, 6903, 699), sweep.ToNearest.Tuple);
        Assert.Equal((148, 104, 5), sweep.Split);
        Assert.Equal((99, 80, 1), sweep.SplitPositions);
        Assert.Equal(17683, sweep.Centred0.Near);
        Assert.Equal(17364, sweep.Centred4.Near);
        Assert.Equal((5372, 1299, 1186), sweep.Pair0);
        Assert.Equal((5054, 1179, 747), sweep.Pair4);
        Assert.Equal((7615, 2775, 1004), sweep.Several);
        Assert.Equal((731, 622, 3052), sweep.SeveralRivals);
        Assert.Equal(7, sweep.DrawnDiffers);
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

    /// <summary>One bucket count per distance class.</summary>
    private sealed class Buckets
    {
        public int Near { get; private set; }
        public int Within { get; private set; }
        public int Far { get; private set; }
        public int None { get; private set; }

        public (int Near, int Within, int Far, int None) Tuple => (Near, Within, Far, None);

        public void Add(float z, int? ground)
        {
            if (ground is not { } g)
            {
                None++;
                return;
            }

            var d = Math.Abs((double)z - g);
            if (d <= 0.5)
            {
                Near++;
            }
            else if (d <= 8)
            {
                Within++;
            }
            else
            {
                Far++;
            }
        }
    }

    /// <summary>One pass over every level of a tree, loading each once and keeping only counts.</summary>
    private sealed class Sweep
    {
        private int _split;
        private int _splitTowardZero;
        private int _splitNearest;
        private int _positions;
        private int _positionsTowardZero;
        private int _positionsNearest;
        private int _pair0;
        private int _pair0Mine;
        private int _pair0Rival;
        private int _pair4;
        private int _pair4Mine;
        private int _pair4Rival;
        private int _several;
        private int _severalHighest;
        private int _severalLowerOnly;
        private int _severalLowest;
        private int _severalFirst;
        private int _severalLast;

        public int Levels { get; private set; }
        public int Placements { get; private set; }
        public int DrawnDiffers { get; private set; }
        public Buckets TowardZero { get; } = new();
        public Buckets ToNearest { get; } = new();
        public Buckets Centred0 { get; } = new();
        public Buckets Centred4 { get; } = new();
        public (int, int, int) Split => (_split, _splitTowardZero, _splitNearest);
        public (int, int, int) SplitPositions => (_positions, _positionsTowardZero, _positionsNearest);
        public (int, int, int) Pair0 => (_pair0, _pair0Mine, _pair0Rival);
        public (int, int, int) Pair4 => (_pair4, _pair4Mine, _pair4Rival);
        public (int, int, int) Several => (_several, _severalHighest, _severalLowerOnly);
        public (int, int, int) SeveralRivals => (_severalLowest, _severalFirst, _severalLast);

        public static Sweep Run(BosLevelLocator locator, string root)
        {
            var sweep = new Sweep();
            foreach (var directory in locator.Levels)
            {
                if (!locator.TryLoad(directory, out var level, out _))
                {
                    continue;
                }

                sweep.Levels++;
                var dataFile = BosDataFile.Parse(File.ReadAllBytes(Path.Combine(root, directory.DataFilePath)),
                    directory.DataFilePath);
                var slot = level.Slots[BosLevelRecord.PlacementSlot];
                Assert.True(slot.IsResolved, directory.Code);
                var bytes = new byte[slot.Section.Size];
                using (var stream = File.OpenRead(Path.Combine(root, slot.ClumpPath!)))
                {
                    stream.Position = slot.Section.Offset;
                    stream.ReadExactly(bytes);
                }

                var list = BosPlacementList.Parse(bytes, dataFile, directory.Code);
                foreach (var placement in list.Entries)
                {
                    sweep.Add(level.World, placement);
                }
            }

            return sweep;
        }

        private static bool Near(float z, int? ground)
        {
            return ground is { } g && Math.Abs((double)z - g) <= 0.5;
        }

        private void Add(BosWorldFile world, BosPlacement placement)
        {
            Placements++;
            float x = placement.X, y = placement.Y, z = placement.Z;
            var matches = BosGroundQuery.Matches(world, x, y);
            var ground = BosGroundQuery.Highest(matches);
            var nearest = BosGroundQuery.Highest(world, x, y, BosGroundArithmetic.ToNearest);
            TowardZero.Add(z, ground);
            ToNearest.Add(z, nearest);
            AddSplit(placement.IsPosition, z, ground, nearest);
            AddRivals(world, x, y, z, ground);
            AddOverlaps(matches, z, ground);
            DrawnDiffers += Drawn(world, x, y) != nearest ? 1 : 0;
        }

        private void AddSplit(bool position, float z, int? ground, int? nearest)
        {
            if (ground == nearest)
            {
                return;
            }

            var mine = Near(z, ground) && !Near(z, nearest) ? 1 : 0;
            var rival = Near(z, nearest) && !Near(z, ground) ? 1 : 0;
            _split++;
            _splitTowardZero += mine;
            _splitNearest += rival;
            if (position)
            {
                _positions++;
                _positionsTowardZero += mine;
                _positionsNearest += rival;
            }
        }

        private void AddRivals(BosWorldFile world, float x, float y, float z, int? ground)
        {
            var centred0 = Rival(world, x, y, 0);
            var centred4 = Rival(world, x, y, 4);
            Centred0.Add(z, centred0);
            Centred4.Add(z, centred4);
            if (centred0 != ground)
            {
                _pair0++;
                _pair0Mine += Near(z, ground) && !Near(z, centred0) ? 1 : 0;
                _pair0Rival += Near(z, centred0) && !Near(z, ground) ? 1 : 0;
            }

            if (centred4 != ground)
            {
                _pair4++;
                _pair4Mine += Near(z, ground) && !Near(z, centred4) ? 1 : 0;
                _pair4Rival += Near(z, centred4) && !Near(z, ground) ? 1 : 0;
            }
        }

        private void AddOverlaps(IReadOnlyList<BosGroundMatch> matches, float z, int? ground)
        {
            var heights = matches.Select(static match => match.Height).Distinct().ToList();
            if (heights.Count < 2)
            {
                return;
            }

            _several++;
            if (Near(z, ground))
            {
                _severalHighest++;
            }
            else if (heights.Exists(height => Near(z, height)))
            {
                _severalLowerOnly++;
            }

            _severalLowest += Near(z, heights.Min()) ? 1 : 0;
            _severalFirst += Near(z, matches[0].Height) ? 1 : 0;
            _severalLast += Near(z, matches[^1].Height) ? 1 : 0;
        }

        /// <summary>
        ///     The rival reading: the query's cell, list, flag and rectangle tests and toward-zero local frame, with the
        ///     sample cells centred at 4 i + <paramref name="offset" />: floor((u - (offset - 2)) / 4) in double.
        /// </summary>
        private static int? Rival(BosWorldFile world, float x, float y, int offset)
        {
            if (!BosGroundQuery.TryCell(world.Header, x, y, BosGroundArithmetic.TowardZero, out var column,
                    out var row))
            {
                return null;
            }

            int? best = null;
            foreach (var index in world.Ground.CellLists[row * world.Header.GroundColumns + column])
            {
                var record = world.Ground.Records[index];
                if ((record.Flags & BosGroundRecord.DisabledFlag) != 0 ||
                    !(record.X0 <= x && record.Y0 <= y && x <= record.X1 && y <= record.Y1))
                {
                    continue;
                }

                var patch = world.Ground.PatchAt(record.PatchOffset);
                var (u, v) = BosGroundQuery.Local(record, x, y, BosGroundArithmetic.TowardZero);
                var c = Math.Floor((u - (offset - 2.0)) / 4) - patch.X0;
                var r = Math.Floor((v - (offset - 2.0)) / 4) - patch.Y0;
                if (c >= 0 && c < patch.Width && r >= 0 && r < patch.Height)
                {
                    var height = BosGroundQuery.Height(record, patch, (int)c, (int)r);
                    best = best is { } known ? Math.Max(known, height) : height;
                }
            }

            return best;
        }

        /// <summary>
        ///     The collision layer's rule in double: every drawable record (flag bit 1 clear, a non-empty patch, a frame) over
        ///     its whole patch, no cell list and no rectangle, sample floor(u / 4) of u = dx c + dy s, v = -dx s + dy c (bit
        ///     0: dx s - dy c), c and s the stored words over 32767; the highest answer.
        /// </summary>
        private static int? Drawn(BosWorldFile world, float x, float y)
        {
            int? best = null;
            foreach (var record in world.Ground.Records)
            {
                var patch = world.Ground.PatchAt(record.PatchOffset);
                if ((record.Flags & BosGroundRecord.DisabledFlag) != 0 || patch.Width == 0 || patch.Height == 0 ||
                    (record.Cosine == 0 && record.Sine == 0))
                {
                    continue;
                }

                double c = record.Cosine / 32767.0, s = record.Sine / 32767.0;
                double dx = (double)x - record.OriginX, dy = (double)y - record.OriginY;
                var u = dx * c + dy * s;
                var v = (record.Flags & BosGroundRecord.MirroredFlag) == 0 ? -dx * s + dy * c : dx * s - dy * c;
                var column = Math.Floor(u / 4) - patch.X0;
                var row = Math.Floor(v / 4) - patch.Y0;
                if (column >= 0 && column < patch.Width && row >= 0 && row < patch.Height)
                {
                    var height = BosGroundQuery.Height(record, patch, (int)column, (int)row);
                    best = best is { } known ? Math.Max(known, height) : height;
                }
            }

            return best;
        }
    }
}

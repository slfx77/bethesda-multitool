using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the PS2 world geometry readers over every level of the PS2 build tree
///     (implementation plan S2): <see cref="BosVifStream" />, <see cref="BosVifBatch" />, <see cref="BosStripAssembler" />
///     and <see cref="BosElementPlacement" />. Every figure was measured beforehand by the census scripts staged with this
///     slice (scripts/census_strips.py, census_placement.py, census_placement_rivals.py, census_threshold_margins.py,
///     all through bosvif.py, a mirror of these readers), never read back from the code under test. The disc is swept
///     once (worlds through <see cref="BosLevelLocator" />) and the figures asserted together.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosVifRetailTests
{
    [Fact]
    public void Ps2Worlds_EveryBatchFillsItsSlotsAndEveryElementSitsInItsOwnBox()
    {
        var root = RequirePs2Build();
        var locator = new BosLevelLocator(root);
        var sweep = new GeometrySweep();
        foreach (var directory in locator.Levels)
        {
            Assert.True(locator.TryLoad(directory, out var level, out var reason), reason);
            Assert.Equal(BosPlatform.Ps2, level.Platform);
            sweep.Add(directory, level.World);
        }

        Assert.Empty(sweep.Refusals);
        Assert.Equal(54, sweep.Worlds);

        // ⚑ Spec 6.3: 6,505 distinct packets hold 64,919 distinct batches (456,879 counting element references), program
        // 70 with one NREG 3 tag or program 72 with two NREG 4 tags, positions always in offset mode, and the UV writes
        // equal NLOOP and land on the slots' first registers on every batch.
        Assert.Equal((6505, 64919, 456879), (sweep.Packets, sweep.Batches, sweep.ReferenceBatches));
        Assert.Equal("70/1/3 x51189, 72/2/4 x13730", sweep.ProgramCensus);
        Assert.Equal(64919, sweep.PositionsInOffsetMode);
        Assert.Equal(64919, sweep.UvWritesEqualNloop);
        Assert.Equal((0, 0), (sweep.UvWritesOutsideSlots, sweep.SlotsWithoutUv));

        // ⚑ Spec 6.4: every distinct batch fills every slot, never copies from an undefined slot and never names a slot
        // past NLOOP; the fill entries are (3, 0, 3) on program 70 and (5, 0, 5) on program 72; no control value sets
        // bits 9..14 (53,139,597 triple components and 863,592 extra-copy components, counting element references);
        // 8,964,408 real triples are self-copies.
        Assert.Equal(64919, sweep.BatchesFillingEverySlot);
        Assert.Equal((0, 0, 0), (sweep.CopiesFromUndefined, sweep.OutOfRangeValues, sweep.TrianglesWithUndefinedSlots));
        Assert.Equal("70 (3, 0, 3) (3, 0, 3) x51189, 72 (5, 0, 5) (5, 0, 5) x13730", sweep.FillCensus);
        Assert.Equal((53139597L, 863592L, 0L), (sweep.TripleComponents, sweep.ExtraCopyComponents,
            sweep.ReservedBitValues));
        Assert.Equal(8964408L, sweep.SelfCopyTriples);

        // ⛔ Controls that discriminate on the same batches: triple j read as pool vertex j fills none; dropping every
        // copy fills 5,591.
        Assert.Equal(0, sweep.VertexJFills);
        Assert.Equal(5591, sweep.NoCopyFills);

        // ⚑ In C levels, counting element references: 18,771,862 drawn triangles, 3,046,280 repeating a pool vertex.
        Assert.Equal((18771862L, 3046280L, 15725582L), (sweep.CDrawn, sweep.CIndexRepeats, sweep.CKept));

        // ⚑ Spec 5.1: the VIF adds the element position to every vertex (offset mode, row = position), and rule 5.1 puts
        // every vertex within 1 unit of the element's own box on 80,212 of the 80,213 drawable elements (78,387 within
        // 0.25; the largest miss among them 0.926). The one misfit is BAR's element 22, whose stored cosine and sine
        // (20298, -28988) are a vector of length 1.08.
        Assert.Equal(0L, sweep.OffsetPositionMismatches);
        Assert.Equal((80213, 80212, 78387), (sweep.Drawable, sweep.WithinOne, sweep.WithinQuarter));
        Assert.InRange(sweep.LargestFittingExcess, 0.92, 0.93);
        var misfit = Assert.Single(sweep.Misfits);
        Assert.Equal(("BAR", 22, 20298, -28988, 1.08), (misfit.Code.ToUpperInvariant(), misfit.Index, misfit.Cosine,
            misfit.Sine, Math.Round(misfit.Scale, 2)));
        Assert.True(misfit.Excess > 30, misfit.Excess.ToString(CultureInfo.InvariantCulture));

        // ⛔ Rivals, on the rotated elements (60,006 of the 80,213; 20,207 are the identity). Rotating before adding,
        // (R v + p) / 4, fits 91, every one an element it moves by no more than 2 units (where a 1-unit box test cannot
        // tell), and fails all 59,914 it moves further. Dividing by 16 fits 113, every one an element whose box holds
        // the world origin (a shrink toward it cannot leave such a box), and fails all 59,893 others.
        Assert.Equal((60006, 20207), (sweep.Rotated, sweep.Identity));
        Assert.Equal((91, 59914, 0), (sweep.RotateFirstFits, sweep.RotateFirstSeparated,
            sweep.RotateFirstFitsSeparated));
        Assert.Equal((113, 59893, 0), (sweep.SixteenthFits, sweep.OriginOutside, sweep.SixteenthFitsOriginOutside));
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

    /// <summary>An element that misses its box: where it is, its stored cosine and sine, their length, and the miss.</summary>
    private sealed record Misfit(string Code, int Index, int Cosine, int Sine, double Scale, double Excess);

    /// <summary>One pass over every PS2 world, keeping only counts.</summary>
    private sealed class GeometrySweep
    {
        private readonly Dictionary<string, int> _programs = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _fills = new(StringComparer.Ordinal);

        public List<string> Refusals { get; } = [];
        public List<Misfit> Misfits { get; } = [];
        public int Worlds { get; private set; }
        public int Packets { get; private set; }
        public int Batches { get; private set; }
        public int ReferenceBatches { get; private set; }
        public int PositionsInOffsetMode { get; private set; }
        public int UvWritesEqualNloop { get; private set; }
        public int UvWritesOutsideSlots { get; private set; }
        public int SlotsWithoutUv { get; private set; }
        public int BatchesFillingEverySlot { get; private set; }
        public int CopiesFromUndefined { get; private set; }
        public int OutOfRangeValues { get; private set; }
        public int TrianglesWithUndefinedSlots { get; private set; }
        public long TripleComponents { get; private set; }
        public long ExtraCopyComponents { get; private set; }
        public long ReservedBitValues { get; private set; }
        public long SelfCopyTriples { get; private set; }
        public int VertexJFills { get; private set; }
        public int NoCopyFills { get; private set; }
        public long CDrawn { get; private set; }
        public long CIndexRepeats { get; private set; }
        public long CKept { get; private set; }
        public long OffsetPositionMismatches { get; private set; }
        public int Drawable { get; private set; }
        public int WithinOne { get; private set; }
        public int WithinQuarter { get; private set; }
        public double LargestFittingExcess { get; private set; }
        public int Rotated { get; private set; }
        public int Identity { get; private set; }
        public int RotateFirstFits { get; private set; }
        public int RotateFirstSeparated { get; private set; }
        public int RotateFirstFitsSeparated { get; private set; }
        public int SixteenthFits { get; private set; }
        public int OriginOutside { get; private set; }
        public int SixteenthFitsOriginOutside { get; private set; }

        public string ProgramCensus => Describe(_programs);

        public string FillCensus => Describe(_fills);

        public void Add(BosLevelDirectory directory, BosWorldFile world)
        {
            Worlds++;
            var section = world.Section;
            var cLevel = directory.Chapter.StartsWith('C') || directory.Chapter.StartsWith('c');
            var references = world.Elements.Where(e => !e.IsWater).GroupBy(e => (int)e.PayloadOffset)
                .ToDictionary(g => g.Key, g => g.Count());
            var raw = new Dictionary<int, IReadOnlyList<BosVifBatch>>();
            foreach (var packet in world.Payloads.Packets)
            {
                var bytes = section.Span.Slice(packet.Offset, packet.Length);
                if (!TryRead(directory, bytes, BosVifRow.Zero, out var batches))
                {
                    continue;
                }

                raw[packet.Offset] = batches;
                AddPacket(batches, references[packet.Offset], cLevel);
            }

            foreach (var element in world.Elements)
            {
                if (element.IsWater || !raw.TryGetValue((int)element.PayloadOffset, out var stored))
                {
                    continue;
                }

                var length = (int)element.Word08 * BosVifStream.QwordLength;
                var span = section.Span.Slice((int)element.PayloadOffset, length);
                if (TryRead(directory, span, BosVifRow.FromElement(element), out var offset))
                {
                    AddPlacement(directory.Code, element, stored, offset);
                }
            }
        }

        private bool TryRead(BosLevelDirectory directory, ReadOnlySpan<byte> packet, BosVifRow row,
            out IReadOnlyList<BosVifBatch> batches)
        {
            if (BosVifBatch.TryReadPacket(packet, row, BosVifLayout.World, out batches, out var error))
            {
                return true;
            }

            Refusals.Add(directory.Code + ": " + error);
            return false;
        }

        private void AddPacket(IReadOnlyList<BosVifBatch> batches, int references, bool cLevel)
        {
            Packets++;
            foreach (var batch in batches)
            {
                Batches++;
                ReferenceBatches += references;
                Count(_programs, string.Create(CultureInfo.InvariantCulture,
                    $"{batch.Program}/{batch.GifTags.Count}/{batch.RegisterCount}"));
                Count(_fills, string.Create(CultureInfo.InvariantCulture,
                    $"{batch.Program} {Triple(batch.Triples[0])} {Triple(batch.Triples[1])}"));
                PositionsInOffsetMode += batch.PositionsOffsetMode ? 1 : 0;
                UvWritesEqualNloop += batch.UvWrites == batch.LoopCount ? 1 : 0;
                UvWritesOutsideSlots += batch.UvWritesOutsideSlots;

                var strip = BosStripAssembler.Assemble(batch);
                BatchesFillingEverySlot += strip.FillsEverySlot ? 1 : 0;
                CopiesFromUndefined += strip.CopiesFromUndefined;
                OutOfRangeValues += strip.OutOfRangeValues;
                TrianglesWithUndefinedSlots += strip.TrianglesWithUndefinedSlots;
                SlotsWithoutUv += strip.SlotsWithoutUv;
                ReservedBitValues += (long)references * strip.ReservedBitValues;
                TripleComponents += (long)references * 3 * batch.Triples.Count;
                ExtraCopyComponents += (long)references * 4 * batch.ExtraCopies.Count;
                var registers = batch.RegisterCount;
                SelfCopyTriples += (long)references * batch.Triples.Skip(BosVifBatch.FillTriples).Count(t =>
                    BosStripAssembler.SlotOf(t.B, registers) == BosStripAssembler.SlotOf(t.C, registers));
                if (cLevel)
                {
                    CDrawn += (long)references * strip.DrawnTriangles;
                    CIndexRepeats += (long)references * strip.IndexRepeatTriangles;
                    CKept += (long)references * strip.Triangles.Count;
                }

                CountRivals(batch);
            }
        }

        /// <summary>
        ///     The two rival readings, through the production assembler: two more fill entries make triple j carry pool
        ///     vertex j (filling only if every slot holds a vertex below n), and b set to c turns every copy into a
        ///     self-copy that moves nothing, with the extra copies dropped.
        /// </summary>
        private void CountRivals(BosVifBatch batch)
        {
            var vertexJ = BosStripAssembler.Assemble(batch.LoopCount, batch.RegisterCount,
                [batch.Triples[0], batch.Triples[1], .. batch.Triples], batch.ExtraCopies, batch.SlotUvs);
            VertexJFills += vertexJ.FillsEverySlot && vertexJ.Slots.All(s => s.PoolIndex < batch.PoolCount) ? 1 : 0;

            var noCopies = BosStripAssembler.Assemble(batch.LoopCount, batch.RegisterCount,
                [.. batch.Triples.Select(t => t with { B = t.C })], [], batch.SlotUvs);
            NoCopyFills += noCopies.FillsEverySlot ? 1 : 0;
        }

        private void AddPlacement(string code, BosWorldElement element, IReadOnlyList<BosVifBatch> stored,
            IReadOnlyList<BosVifBatch> offset)
        {
            Drawable++;
            var rotation = BosElementRotation.Of(element);
            var rotated = BosElementPlacement.IsRotated(element);
            double excess = 0;
            double rotateFirst = 0;
            double sixteenth = 0;
            double separation = 0;
            for (var b = 0; b < offset.Count; b++)
            {
                for (var v = 0; v < offset[b].Positions.Count; v++)
                {
                    var q = offset[b].Positions[v];
                    var s = stored[b].Positions[v];
                    if (q.X != s.X + element.PositionX || q.Y != s.Y + element.PositionY ||
                        q.Z != s.Z + element.PositionZ)
                    {
                        OffsetPositionMismatches++;
                    }

                    var world = BosElementPlacement.WorldPosition(element, q);
                    excess = Math.Max(excess, Excess(element, world));
                    var (rx, ry) = rotation.Apply(s.X, s.Y);
                    var first = new BosWorldPoint((rx + element.PositionX) / 4.0, (ry + element.PositionY) / 4.0,
                        q.Z / 4.0);
                    rotateFirst = Math.Max(rotateFirst, Excess(element, first));
                    separation = Math.Max(separation, Distance(world, first));
                    sixteenth = Math.Max(sixteenth,
                        Excess(element, new BosWorldPoint(world.X / 4.0, world.Y / 4.0, world.Z / 4.0)));
                }
            }

            WithinOne += excess <= 1.0 ? 1 : 0;
            WithinQuarter += excess <= 0.25 ? 1 : 0;
            if (excess <= 1.0)
            {
                LargestFittingExcess = Math.Max(LargestFittingExcess, excess);
            }
            else
            {
                Misfits.Add(new Misfit(code, element.Index, element.Cosine, element.Sine, rotation.Scale, excess));
            }

            if (!rotated)
            {
                Identity++;
                return;
            }

            Rotated++;
            var separated = separation > 2.0;
            var originOutside = !HoldsOrigin(element);
            RotateFirstFits += rotateFirst <= 1.0 ? 1 : 0;
            RotateFirstSeparated += separated ? 1 : 0;
            RotateFirstFitsSeparated += rotateFirst <= 1.0 && separated ? 1 : 0;
            SixteenthFits += sixteenth <= 1.0 ? 1 : 0;
            OriginOutside += originOutside ? 1 : 0;
            SixteenthFitsOriginOutside += sixteenth <= 1.0 && originOutside ? 1 : 0;
        }

        /// <summary>The largest distance by which a coordinate of <paramref name="point" /> leaves the element's box.</summary>
        private static double Excess(BosWorldElement element, BosWorldPoint point)
        {
            return Math.Max(Outside(point.X, element.BoundsMin.X, element.BoundsMax.X),
                Math.Max(Outside(point.Y, element.BoundsMin.Y, element.BoundsMax.Y),
                    Outside(point.Z, element.BoundsMin.Z, element.BoundsMax.Z)));
        }

        private static double Outside(double value, double minimum, double maximum)
        {
            if (value < minimum)
            {
                return minimum - value;
            }

            return value > maximum ? value - maximum : 0;
        }

        private static bool HoldsOrigin(BosWorldElement element)
        {
            return element.BoundsMin.X - 1.0 <= 0 && 0 <= element.BoundsMax.X + 1.0 &&
                   element.BoundsMin.Y - 1.0 <= 0 && 0 <= element.BoundsMax.Y + 1.0 &&
                   element.BoundsMin.Z - 1.0 <= 0 && 0 <= element.BoundsMax.Z + 1.0;
        }

        private static double Distance(BosWorldPoint a, BosWorldPoint b)
        {
            var (dx, dy, dz) = (a.X - b.X, a.Y - b.Y, a.Z - b.Z);
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private static string Triple(BosStripTriple t)
        {
            return string.Create(CultureInfo.InvariantCulture, $"({t.A}, {t.B}, {t.C})");
        }

        private static void Count(Dictionary<string, int> counts, string key)
        {
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }

        private static string Describe(Dictionary<string, int> counts)
        {
            return string.Join(", ", counts.OrderBy(c => c.Key, StringComparer.Ordinal)
                .Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Key} x{c.Value}")));
        }
    }
}

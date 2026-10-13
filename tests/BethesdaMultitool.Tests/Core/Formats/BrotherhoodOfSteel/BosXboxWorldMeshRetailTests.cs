using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Xbox world geometry over every level of the Xbox disc's extracted tree
///     (BoS level plan, slice S5): <see cref="BosXboxWorldMesh" /> on every distinct mesh record, and placement rule 5.1
///     (<see cref="BosElementPlacement" />) on every drawable element, with the S2 controls. Every figure was measured
///     beforehand by the S5 package's scripts (census_xbox_mesh.py, census_xbox_placement.py, census_xbox_controls.py,
///     census_xbox_records_small.py, all through bosxbox.py, a mirror of these readers), never read back from the code
///     under test. The disc is swept once (worlds through <see cref="BosLevelLocator" />) and the figures asserted
///     together.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosXboxWorldMeshRetailTests
{
    [Fact]
    public void XboxWorlds_EveryRecordTilesAndEveryElementSitsInItsOwnBox()
    {
        var root = RequireXboxTree();
        var locator = new BosLevelLocator(root);
        var sweep = new GeometrySweep();
        var refused = new List<string>();
        foreach (var directory in locator.Levels)
        {
            if (!locator.TryLoad(directory, out var level, out var reason))
            {
                refused.Add(directory.Code + ": " + reason);
                continue;
            }

            Assert.Equal(BosPlatform.Xbox, level.Platform);
            sweep.Add(directory, level);
        }

        // ⚑ Spec 1.2: the Xbox disc ships no world for LAB_2b; the other 53 load.
        Assert.Contains("the Xbox disc ships no world for LAB_2b", Assert.Single(refused), StringComparison.Ordinal);
        Assert.Equal(53, sweep.Worlds);
        Assert.Empty(sweep.Problems);

        // ⚑ Spec 7.1, 7.2: 6,392 distinct records, all on an absolute 128-byte boundary; the vertex block's stored length is
        // 16 x the count on every one and every record decodes. ⛔ Rivals over the same records: vertex strides 12, 20, 24
        // and 32 tile none; the record's +4 and +12 read swapped tile 1; the loader's negated count read as stored tiles 0.
        Assert.Equal((6392, 6392, 6392), (sweep.Records, sweep.Aligned, sweep.Decoded));
        Assert.Equal("16: 6392, 12: 0, 20: 0, 24: 0, 32: 0", sweep.StrideCensus);
        Assert.Equal((1, 0), (sweep.TilesSwapped, sweep.TilesNegated));

        // ⚑ Spec 7.2: the largest index is the vertex count minus 1 on every record. ⛔ Rivals: with +4 and +12 swapped it
        // is the "vertex count" minus 1 on 1; read as u32 the buffer stays below the count on 0.
        Assert.Equal((6392, 1, 0), (sweep.MaxIndexIsCountMinusOne, sweep.MaxIndexIsSwappedMinusOne,
            sweep.U32IndicesBelowCount));

        // ⚑ Spec 7.3: one strip over the whole index count, 4,129,187 triangles of which 1,911,267 repeat an index,
        // leaving 2,217,920 real ones; no record keeps none. ⛔ Control: a triangle LIST needs a multiple of 3 indices,
        // which 2,387 of the 6,392 counts are. Per element reference: 27,735,170 drawn, 12,729,137 stitches, 15,006,033
        // kept.
        Assert.Equal((4129187L, 1911267L, 2217920L), (sweep.Drawn, sweep.Stitches, sweep.Kept));
        Assert.Equal((0, 2387), (sweep.RecordsKeepingNone, sweep.IndexCountMultipleOfThree));
        Assert.Equal((27735170L, 12729137L, 15006033L), (sweep.ElementDrawn, sweep.ElementStitches,
            sweep.ElementKept));

        // ⚑ Spec 7.2: NORMSHORT3 normals within 1% of unit length on 2,324,080 of 2,329,616 record vertices, zero on
        // 5,463, 73 others; UVs 0..32733.
        Assert.Equal((2329616L, 2324080L, 5463L, 73L), (sweep.Vertices, sweep.UnitNormals, sweep.ZeroNormals,
            sweep.OtherNormals));
        Assert.Equal((0, 32733), (sweep.SmallestUv, sweep.LargestUv));

        // ⚑ Spec 5.1 on the Xbox: every vertex within 1 unit of the element's own box on 77,105 of the 77,106 drawable
        // elements (75,313 within 0.25; the largest miss among them 0.926). The misfit is BAR's element 23, whose stored
        // cosine and sine (20298, -28988) are a vector of length 1.08.
        Assert.Equal((77106, 77105, 75313), (sweep.Drawable, sweep.WithinOne, sweep.WithinQuarter));
        Assert.InRange(sweep.LargestFittingExcess, 0.92, 0.93);
        var misfit = Assert.Single(sweep.Misfits);
        Assert.Equal(("BAR", 23, 20298, -28988, 1.08), (misfit.Code.ToUpperInvariant(), misfit.Index, misfit.Cosine,
            misfit.Sine, Math.Round(misfit.Scale, 2)));
        Assert.True(misfit.Excess > 30, misfit.Excess.ToString(CultureInfo.InvariantCulture));

        // ⛔ Rivals (the S2 controls), on the 57,390 rotated elements (19,716 are the identity). Rotating before adding,
        // (R v + p) / 4, fits 88, every one an element it moves by no more than 2 units, and fails all 57,301 it moves
        // further. Dividing by 16 fits 111, every one an element whose box (grown by 1 unit) holds the world origin, and
        // fails all 57,279 others.
        Assert.Equal((57390, 19716), (sweep.Rotated, sweep.Identity));
        Assert.Equal((88, 57301, 0), (sweep.RotateFirstFits, sweep.RotateFirstSeparated,
            sweep.RotateFirstFitsSeparated));
        Assert.Equal((111, 57279, 0), (sweep.SixteenthFits, sweep.OriginOutside, sweep.SixteenthFitsOriginOutside));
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

    /// <summary>An element that misses its box: where it is, its stored cosine and sine, their length, and the miss.</summary>
    private sealed record Misfit(string Code, int Index, int Cosine, int Sine, double Scale, double Excess);

    /// <summary>One pass over every Xbox world, keeping only counts.</summary>
    private sealed class GeometrySweep
    {
        private static readonly int[] RivalStrides = [12, 20, 24, 32];

        /// <summary>The stride census in report order: the stated 16, then its rivals.</summary>
        private static readonly int[] CensusStrides = [16, 12, 20, 24, 32];

        private readonly Dictionary<int, int> _strides = new() { [16] = 0, [12] = 0, [20] = 0, [24] = 0, [32] = 0 };

        public List<string> Problems { get; } = [];
        public List<Misfit> Misfits { get; } = [];
        public int Worlds { get; private set; }
        public int Records { get; private set; }
        public int Aligned { get; private set; }
        public int Decoded { get; private set; }
        public int TilesSwapped { get; private set; }
        public int TilesNegated { get; private set; }
        public int MaxIndexIsCountMinusOne { get; private set; }
        public int MaxIndexIsSwappedMinusOne { get; private set; }
        public int U32IndicesBelowCount { get; private set; }
        public int RecordsKeepingNone { get; private set; }
        public int IndexCountMultipleOfThree { get; private set; }
        public long Drawn { get; private set; }
        public long Stitches { get; private set; }
        public long Kept { get; private set; }
        public long ElementDrawn { get; private set; }
        public long ElementStitches { get; private set; }
        public long ElementKept { get; private set; }
        public long Vertices { get; private set; }
        public long UnitNormals { get; private set; }
        public long ZeroNormals { get; private set; }
        public long OtherNormals { get; private set; }
        public int SmallestUv { get; private set; } = int.MaxValue;
        public int LargestUv { get; private set; } = int.MinValue;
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

        public string StrideCensus => string.Join(", ", CensusStrides.Select(stride =>
            string.Create(CultureInfo.InvariantCulture, $"{stride}: {_strides[stride]}")));

        public void Add(BosLevelDirectory directory, BosLevel level)
        {
            Worlds++;
            var world = level.World;
            var section = world.Section.Span;
            var meshes = new Dictionary<int, BosXboxWorldMesh>();
            foreach (var record in world.Payloads.MeshRecords)
            {
                Records++;
                Aligned += (level.WorldSection.Offset + record.Offset) % 128 == 0 ? 1 : 0;
                CountRivals(section, record);
                if (!BosXboxWorldMesh.TryRead(section, record, out var mesh, out var error))
                {
                    Problems.Add(directory.Code + ": " + error);
                    continue;
                }

                Decoded++;
                meshes[record.Offset] = mesh;
                AddMesh(mesh);
            }

            foreach (var element in world.Elements)
            {
                if (element.IsWater || !meshes.TryGetValue((int)element.PayloadOffset, out var mesh))
                {
                    continue;
                }

                ElementDrawn += mesh.DrawnTriangles;
                ElementStitches += mesh.StitchTriangles;
                ElementKept += mesh.Triangles.Count;
                AddPlacement(directory.Code, element, mesh);
            }
        }

        /// <summary>The rival readings of a record's fields, from the stored bytes (see the test's controls).</summary>
        private void CountRivals(ReadOnlySpan<byte> section, BosXboxWorldMeshRecord record)
        {
            var stored = BinaryPrimitives.ReadUInt32LittleEndian(section[record.VertexBlockOffset..]);
            if (stored == 16L * record.VertexCount)
            {
                _strides[16]++;
            }

            foreach (var stride in RivalStrides)
            {
                _strides[stride] += stored == (long)stride * record.VertexCount ? 1 : 0;
            }

            TilesSwapped += stored == 16L * record.IndexCount ? 1 : 0;
            TilesNegated += stored == unchecked((uint)(16 * -record.VertexCount)) ? 1 : 0;
            var largest = 0;
            for (var i = 0; i < record.IndexCount; i++)
            {
                largest = Math.Max(largest,
                    BinaryPrimitives.ReadUInt16LittleEndian(section[(record.IndexBufferOffset + 2 * i)..]));
            }

            MaxIndexIsCountMinusOne += largest == record.VertexCount - 1 ? 1 : 0;
            MaxIndexIsSwappedMinusOne += largest == record.IndexCount - 1 ? 1 : 0;
            if (BosWorldFile.Fits(section.Length, record.IndexBufferOffset, 4L * record.IndexCount))
            {
                uint widest = 0;
                for (var i = 0; i < record.IndexCount; i++)
                {
                    widest = Math.Max(widest,
                        BinaryPrimitives.ReadUInt32LittleEndian(section[(record.IndexBufferOffset + 4 * i)..]));
                }

                U32IndicesBelowCount += widest < record.VertexCount ? 1 : 0;
            }

            IndexCountMultipleOfThree += record.IndexCount % 3 == 0 ? 1 : 0;
        }

        private void AddMesh(BosXboxWorldMesh mesh)
        {
            Drawn += mesh.DrawnTriangles;
            Stitches += mesh.StitchTriangles;
            Kept += mesh.Triangles.Count;
            RecordsKeepingNone += mesh.Triangles.Count == 0 ? 1 : 0;
            foreach (var vertex in mesh.Vertices)
            {
                Vertices++;
                var n = vertex.Normal;
                var squared = (long)n.X * n.X + (long)n.Y * n.Y + (long)n.Z * n.Z;
                if (squared == 0)
                {
                    ZeroNormals++;
                }
                else if (Math.Abs(Math.Sqrt(squared) / BosXboxWorldMesh.NormalScale - 1) <= 0.01)
                {
                    UnitNormals++;
                }
                else
                {
                    OtherNormals++;
                }

                SmallestUv = Math.Min(SmallestUv, Math.Min(vertex.U, vertex.V));
                LargestUv = Math.Max(LargestUv, Math.Max(vertex.U, vertex.V));
            }
        }

        private void AddPlacement(string code, BosWorldElement element, BosXboxWorldMesh mesh)
        {
            Drawable++;
            var rotation = BosElementRotation.Of(element);
            var rotated = BosElementPlacement.IsRotated(element);
            double excess = 0;
            double rotateFirst = 0;
            double sixteenth = 0;
            double separation = 0;
            foreach (var vertex in mesh.Vertices)
            {
                var s = vertex.Position;
                var world = BosElementPlacement.WorldPositionOfStored(element, s);
                excess = Math.Max(excess, Excess(element, world));
                var (rx, ry) = rotation.Apply(s.X, s.Y);
                var first = new BosWorldPoint((rx + element.PositionX) / 4.0, (ry + element.PositionY) / 4.0,
                    (s.Z + element.PositionZ) / 4.0);
                rotateFirst = Math.Max(rotateFirst, Excess(element, first));
                separation = Math.Max(separation, Distance(world, first));
                sixteenth = Math.Max(sixteenth,
                    Excess(element, new BosWorldPoint(world.X / 4.0, world.Y / 4.0, world.Z / 4.0)));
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
    }
}

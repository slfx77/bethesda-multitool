using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     Bucket B for the placed composite (design 2026-10-28 with the review applied;
///     <c>docs/formats/shadowkey-6r51-entity-composite-20261027.md</c>): every retail zone read through the zone reader,
///     and the placements, heights, doors, tilts, skins and sky it composes pinned against the figures the verifier
///     measured with its own readers (<c>TestOutput/shadowkey-entity-composite-20261027/verify/out</c>), each re-derived
///     by the package's script the way this test computes them (float32 matrix entries from the reader, the documents'
///     mirrored frame-0 positions of the used vertices, every transform in binary64;
///     <c>stage/retail_pins.py</c>), with the control each pin must fail computed here on the same vertices.
///     Since the script-state package (<c>docs/formats/shadowkey-6r51-script-state-20261028.md</c>) every composed node
///     carries its row's Init state: the scale SetScale sets (96 composed rows) and the frame PlayAnimation starts
///     (delfhide's four sequence-8 rows, frame 116). The census reads the vertices at that frame and builds the former
///     and untilted controls at the row's effective scale (its native row's <c>effective.rawScale</c>), so each control
///     differs from the composed matrix by its rule alone. Every pin below was re-derived under that state
///     (<c>TestOutput/shadowkey-script-state-20261027/stage/pc3/composite_pins_state.py</c>, the staged rules' mirror
///     applied to the entity-composite script): none moves.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ShadowkeyEntityCompositeRetailTests
{
    private static readonly Lazy<Census> Measured = new(Measure, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    ///     P1: 8,258 .ent rows, 42 with entity id 1 (two a zone: InitLevel's camera start, 0x10025C64) and 8,216 composed
    ///     placements (every chain resolves). Control: the former composition placed all 8,258.
    /// </summary>
    [Fact]
    public void P1_EveryCreatedRowIsComposed_AndTheCameraStartsAreNot()
    {
        _ = Root();
        var census = Measured.Value;

        Assert.Equal(21, census.Zones);
        Assert.Equal(8_258, census.Rows);
        Assert.Equal(42, census.CameraStarts);
        Assert.All(census.CameraStartsPerZone, static count => Assert.Equal(2, count));
        Assert.Equal(8_216, census.ComposedNodes);
        Assert.Equal(census.ComposedRows, census.ComposedNodes);
        Assert.NotEqual(census.Rows, census.ComposedNodes);
    }

    /// <summary>
    ///     P2, over .ent rows on open cells (the id-1 rows included): with the engine floor 0x1001BD50
    ///     (<see cref="ShadowkeyFloorQuery" />) 1,467 kind-2 rows and 9 of 9 kind-7 rows are stored exactly 128 above it,
    ///     31 kind-2 rows exactly on it, and 2 kind-1 rows at +128. Controls: the float bilinear floor gives 1,446, the
    ///     highest corner 1,323 (both computed here).
    /// </summary>
    [Fact]
    public void P2_TheMobsAreStoredAtTheEngineFloorPlus128()
    {
        _ = Root();
        var census = Measured.Value;

        Assert.Equal(1_467, census.StoredAt128[2]);
        Assert.Equal(31, census.StoredAt0[2]);
        Assert.Equal(9, census.StoredAt128[7]);
        Assert.Equal(2, census.StoredAt128[1]);
        Assert.Equal(1_446, census.FloatBilinearAt128);
        Assert.Equal(1_323, census.HighestCornerAt128);
    }

    /// <summary>
    ///     P3, over composed placements on open cells: the lowest world height of the placed slot's vertices (at the row's
    ///     Init frame and scale) minus
    ///     the engine floor at the placement point, on |d| &lt;= 16, up 16 &lt; d &lt;= 64, float d &gt; 64, down
    ///     -64 &lt;= d &lt; -16, sink d &lt; -64. Kind 2 13 / 1,256 / 157 / 7 / 98, kind 7 0 / 9 / 0 / 0 / 0, kind 1 568 /
    ///     620 / 2,286 / 1,172 / 800 (the id-1 rows excluded; review R-1). Control: the former matrix (yaw only, the raw
    ///     z, the unmirrored record) on the same vertices gives kind 2 97 / 13 / 1,415 / 3 / 3.
    /// </summary>
    [Fact]
    public void P3_TheDrawnHeights_AreTheGamesStaticPicture()
    {
        _ = Root();
        var census = Measured.Value;

        Assert.Equal(new[] { 13, 1_256, 157, 7, 98 }, census.Heights[2]);
        Assert.Equal(new[] { 0, 9, 0, 0, 0 }, census.Heights[7]);
        Assert.Equal(new[] { 568, 620, 2_286, 1_172, 800 }, census.Heights[1]);
        Assert.Equal(new[] { 97, 13, 1_415, 3, 3 }, census.FormerHeights[2]);
        Assert.Equal(new[] { 0, 0, 9, 0, 0 }, census.FormerHeights[7]);
        Assert.Equal(new[] { 668, 1_014, 3_226, 332, 206 }, census.FormerHeights[1]);
    }

    /// <summary>
    ///     P4: the 380 thin kind-11 placements (record z extent at most 64, the placement on the grid), five interior
    ///     points per leaf (x at 0.1 .. 0.9 of the record's x extent, z at its centre, y 0) through the composed node's
    ///     matrix: all five in open cells on 375. Control: the former matrix on the unmirrored record, 19.
    /// </summary>
    [Fact]
    public void P4_TheDoorsHangInTheirDoorways()
    {
        _ = Root();
        var census = Measured.Value;

        Assert.Equal(380, census.ThinDoors);
        Assert.Equal(375, census.DoorsInDoorways);
        Assert.Equal(19, census.FormerDoorsInDoorways);
    }

    /// <summary>
    ///     P5: lothcav's 50 stalagmite placements with |Angle0| or |Angle1| &gt;= 0x3000 (1,050 frame-0 vertices): 54 lie
    ///     outside their cell's floor..ceiling by more than 16 or in a blocked cell. Controls: the two angles dropped 848,
    ///     the former matrix 989. The ceiling is the Read rule of 0x1001BCAC, a test-only helper.
    /// </summary>
    [Fact]
    public void P5_TheTiltedStalagmitesStandInTheirCells()
    {
        _ = Root();
        var census = Measured.Value;

        Assert.Equal(50, census.Stalagmites);
        Assert.Equal(1_050, census.StalagmiteVertices);
        Assert.Equal(54, census.StalagmiteVerticesOutside);
        Assert.Equal(848, census.StalagmiteVerticesOutsideUntilted);
        Assert.Equal(989, census.StalagmiteVerticesOutsideFormer);
    }

    /// <summary>
    ///     P6: startooth (75) and urn (82), 32 x 64, build 32 x 32 images, and 14 of startooth's 20 faces and 10 of urn's 35
    ///     reach a texture coordinate v past 1 (the game shows rows v - 32 there); glasscase (77, 128 x 64) and charnelflame
    ///     (80, 64 x 32) reach none. Control: V over 256 h leaves every v at most 1 on all four.
    /// </summary>
    [Fact]
    public void P6_TallSkinsShowTheirFirstWidthRows()
    {
        var pack = Pack();
        foreach (var (slot, width, shown, past) in new[] { (75, 32, 32, 14), (82, 32, 32, 10), (77, 128, 64, 0), (80, 64, 32, 0) })
        {
            var mesh = Assert.IsType<ShadowkeyMesh>(pack.GetMesh(slot));
            var document = ReadMesh(pack.GetEntryBytes(slot).ToArray(),
                path: ShadowkeyPackBackend.EntryName(slot, pack.Entries[slot].FileName)).Document;
            var png = StandardPng(document.Images[0]);
            Assert.Equal((width, shown), (png.Width, png.Height));
            var primitive = document.Meshes[0].Primitives[0];
            Assert.Equal(past, primitive.Indices.Chunk(3).Count(face => face.Any(i => primitive.Vertices[i].TexCoord.Y > 1f)));
            var formerPast = mesh.Faces.Count(face => new[] { face.T0, face.T1, face.T2 }
                .Any(t => mesh.Uvs[t].V / (256f * mesh.Textures.Height) > 1f));
            Assert.Equal(0, formerPast);
        }
    }

    /// <summary>
    ///     P7: every zone's sky node carries <see cref="ShadowkeyModelUnits.SkyMatrix" />, and azra's six dome rings (the
    ///     distinct record y values of its sky) sit at -89.0, -17.1, +4.6, +29.6, +58.0 and +89.3 degrees seen from the eye
    ///     (within 0.2; verify/out/skyring.txt, the eye-centred sky). Control: the former MeshToZone placement gives
    ///     -89.4 / -40.0 / -26.3 / -10.4 / +12.2 / +87.1.
    /// </summary>
    [Fact]
    public void P7_TheSkyIsTurnedDoubledAndLifted()
    {
        _ = Root();
        var census = Measured.Value;

        Assert.Equal(21, census.SkyMatrices);
        double[] game = [-89.0, -17.1, 4.6, 29.6, 58.0, 89.3];
        double[] former = [-89.4, -40.0, -26.3, -10.4, 12.2, 87.1];
        Assert.Equal(6, census.AzraRings.Count);
        for (var k = 0; k < 6; k++)
        {
            Assert.InRange(census.AzraRings[k].Game, game[k] - 0.2, game[k] + 0.2);
            Assert.InRange(census.AzraRings[k].Former, former[k] - 0.2, former[k] + 0.2);
        }
    }

    /// <summary>P8: every sampler of every composed zone document is Nearest/Nearest (the game samples point-wise).</summary>
    [Fact]
    public void P8_EverySamplerIsPointSampled()
    {
        _ = Root();
        var census = Measured.Value;

        Assert.True(census.Samplers > 21);
        Assert.Equal(0, census.FilteredSamplers);
    }

    /// <summary>
    ///     P9: the closed records wound clockwise as stored are exactly door_5units_right, door_7units_right, woodenbucket
    ///     and ax (census-12's settled set; the game draws their insides). The closed count is not pinned.
    /// </summary>
    [Fact]
    public void P9_TheFourClockwiseClosedRecords()
    {
        var pack = Pack();
        var reversed = Enumerable.Range(0, pack.Entries.Count)
            .Where(slot => pack.GetMesh(slot) is { } mesh && ShadowkeyMeshModelGeometry.Winding(mesh).IsReversed)
            .Select(slot => pack.Entries[slot].FileName ?? string.Empty).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(new[] { "ax.bin", "door_5units_right.bin", "door_7units_right.bin", "woodenbucket.bin" }, reversed);
    }

    private static string? Root()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (system/apps/6R51)"));
        return root;
    }

    private static ShadowkeyModelPack Pack()
    {
        var root = Root()!;
        return ShadowkeyModelPack.Parse(File.ReadAllBytes(Path.Combine(root, "models.idx")),
            File.ReadAllBytes(Path.Combine(root, "models.huge")),
            Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(root, "models.txt"))), "models.huge");
    }

    /// <summary>One pass over the 21 zones: every figure the tests pin, and each control on the same vertices.</summary>
    private static Census Measure()
    {
        var root = RealAssetPaths.Travels.ShadowkeyRoot()!;
        var census = new Census();
        foreach (var stem in Directory.GetFiles(root, "*.ent").Select(Path.GetFileNameWithoutExtension)
                     .Order(StringComparer.Ordinal))
        {
            MeasureZone(root, stem!, census);
        }

        return census;
    }

    private static void MeasureZone(string root, string stem, Census census)
    {
        var document = ReadRetailZone(root, stem).Document;
        byte[] Bytes(string extension)
        {
            return File.ReadAllBytes(Path.Combine(root, stem + extension));
        }

        var map = ShadowkeyZoneMap.Parse(ShadowkeyCompressedFile.Inflate(Bytes(".zmp"), stem + ".zmp"), stem + ".zmp");
        var prototypes = ShadowkeyCellPrototypes.Parse(ShadowkeyCompressedFile.Inflate(Bytes(".zcp"), stem + ".zcp"),
            stem + ".zcp").Records;
        var nodes = document.Nodes.Where(static n => n.Name.StartsWith("ent:", StringComparison.Ordinal))
            .ToDictionary(static n => n.Name, StringComparer.Ordinal);
        census.Zones++;
        census.ComposedNodes += nodes.Count;
        census.Samplers += document.Samplers.Count;
        census.FilteredSamplers += document.Samplers.Count(static s =>
            s.MinFilter != SceneTextureFilter.Nearest || s.MagFilter != SceneTextureFilter.Nearest);
        var skyNode = document.Nodes.Single(static n => n.Name == ShadowkeyZoneComposition.SkyIdentity);
        if (skyNode.LocalTransform == ShadowkeyModelUnits.SkyMatrix)
        {
            census.SkyMatrices++;
        }

        if (stem == "azra")
        {
            census.AzraRings.AddRange(SkyRings(document, skyNode.LocalTransform));
        }

        var rows = document.NativeStates.Where(static s => s.Kind == ShadowkeyModelNativeState.ZonePlacementsKind)
            .SelectMany(static s => JsonNode.Parse(s.PayloadJson)!["records"]!.AsArray()).Select(static r => r!).ToList();
        var cameraStarts = 0;
        foreach (var row in rows)
        {
            census.Rows++;
            var index = row["index"]!.GetValue<int>();
            var x = row["rawX"]!.GetValue<int>();
            var y = row["rawY"]!.GetValue<int>();
            var z = unchecked((short)row["rawZ"]!.GetValue<int>());
            var angles = row["angles"]!.AsArray().Select(static a => a!.GetValue<int>()).ToArray();
            // The scale the node draws: Init's SetScale where it sets one, else the .ent scale (s16, read as the u16 the
            // matrix takes); the former and untilted controls use it too.
            var scale = unchecked((ushort)row["effective"]!["rawScale"]!.GetValue<int>());
            var kind = row["entityKind"]?.GetValue<int>() ?? -1;
            if (row["cameraStart"]!.GetValue<bool>())
            {
                cameraStarts++;
            }

            var column = x >> 8;
            var line = y >> 8;
            var onGrid = column >= 0 && line >= 0 && column < map.Width && line < map.Height;
            var open = onGrid && !map.Cell(column, line).IsBlocked;
            if (open && kind is 1 or 2 or 7)
            {
                StoredHeight(census, kind, map.Cell(column, line), prototypes[map.Cell(column, line).PrototypeIndex], x, y,
                    z);
            }

            if (!row["composed"]!.GetValue<bool>())
            {
                continue;
            }

            census.ComposedRows++;
            var node = nodes[ShadowkeyZoneComposition.EntityIdentity(index)];
            var m = node.LocalTransform;
            double[] game = [m.M11, m.M12, m.M13, m.M21, m.M22, m.M23, m.M31, m.M32, m.M33, m.M41, m.M42, m.M43];
            var (m00, m01) = ShadowkeyModelUnits.RotationEntries(angles[2], scale);
            var s = scale / 256f;
            double[] former = [m00, m01, 0, 0, 0, s, m01, -m00, 0, x, y, row["rawZ"]!.GetValue<int>()];
            var points = Points(document, node);
            var stored = points.Select(static p => (-p.X, p.Y, p.Z)).ToList();
            if (open && kind is 1 or 2 or 7)
            {
                var cell = map.Cell(column, line);
                var floor = ShadowkeyFloorQuery.Floor(cell, prototypes[cell.PrototypeIndex], x, y);
                census.Heights[kind][Class(points.Min(p => Transform(p, game).Z) - floor)]++;
                census.FormerHeights[kind][Class(stored.Min(p => Transform(p, former).Z) - floor)]++;
            }

            if (kind == 11 && onGrid)
            {
                Door(census, map, points, game, former);
            }

            var name = document.Meshes[document.Nodes[Assert.Single(node.Children)].MeshIndex!.Value].Name;
            if (stem == "lothcav" && name.Contains("stalag", StringComparison.OrdinalIgnoreCase) &&
                Math.Max(Math.Abs((int)unchecked((short)angles[0])), Math.Abs((int)unchecked((short)angles[1]))) >= 0x3000)
            {
                var flat = ShadowkeyModelUnits.RotationMatrix(0, 0, angles[2], scale);
                double[] untilted = [flat.M11, flat.M12, flat.M13, flat.M21, flat.M22, flat.M23, flat.M31, flat.M32,
                    flat.M33, m.M41, m.M42, m.M43];
                census.Stalagmites++;
                census.StalagmiteVertices += points.Count;
                census.StalagmiteVerticesOutside += points.Count(p => OutsideItsCell(map, prototypes, Transform(p, game)));
                census.StalagmiteVerticesOutsideUntilted +=
                    points.Count(p => OutsideItsCell(map, prototypes, Transform(p, untilted)));
                census.StalagmiteVerticesOutsideFormer +=
                    stored.Count(p => OutsideItsCell(map, prototypes, Transform(p, former)));
            }
        }

        census.CameraStarts += cameraStarts;
        census.CameraStartsPerZone.Add(cameraStarts);
    }

    /// <summary>The stored height of a mob or prop row against the engine floor and the two rival floors (P2).</summary>
    private static void StoredHeight(Census census, int kind, ShadowkeyMapCell cell, ShadowkeyCellPrototype prototype,
        int x, int y, int z)
    {
        var floor = ShadowkeyFloorQuery.Floor(cell, prototype, x, y);
        if (z - floor == 128)
        {
            census.StoredAt128[kind]++;
        }

        if (z == floor)
        {
            census.StoredAt0[kind]++;
        }

        if (kind != 2)
        {
            return;
        }

        var c = prototype.FloorCorners;
        var u = (x & 255) / 256.0;
        var v = (y & 255) / 256.0;
        var bilinear = cell.DrawsFloorFromBelow
            ? (int)Math.Round((1 - v) * ((1 - u) * c[3] + u * c[2]) + v * ((1 - u) * c[0] + u * c[1]))
            : floor;
        var highest = cell.DrawsFloorFromBelow ? c.Max() : floor;
        if (z == bilinear + 128)
        {
            census.FloatBilinearAt128++;
        }

        if (z == highest + 128)
        {
            census.HighestCornerAt128++;
        }
    }

    /// <summary>A thin door leaf's five interior points under the game's matrix and under the former one (P4).</summary>
    private static void Door(Census census, ShadowkeyZoneMap map, List<(double X, double Y, double Z)> points,
        double[] game, double[] former)
    {
        var zs = points.Select(static p => p.Z).ToList();
        if (zs.Max() - zs.Min() > 64)
        {
            return;
        }

        census.ThinDoors++;
        var xs = points.Select(static p => p.X).ToList();
        var centre = (zs.Max() + zs.Min()) / 2;
        var inDoorway = true;
        var formerInDoorway = true;
        foreach (var f in new[] { 0.1, 0.3, 0.5, 0.7, 0.9 })
        {
            var vx = xs.Min() + f * (xs.Max() - xs.Min());
            inDoorway &= Open(map, Transform((vx, 0, centre), game));
            formerInDoorway &= Open(map, Transform((-vx, 0, centre), former));
        }

        census.DoorsInDoorways += inDoorway ? 1 : 0;
        census.FormerDoorsInDoorways += formerInDoorway ? 1 : 0;
    }

    /// <summary>
    ///     The distinct points of a placed node's slot at its Init frame (frame 0 unless PlayAnimation starts another), as
    ///     the document shows them (x negated), in binary64.
    /// </summary>
    private static List<(double X, double Y, double Z)> Points(ModelDocument document, SceneNode node)
    {
        var primitive = document.Meshes[document.Nodes[Assert.Single(node.Children)].MeshIndex!.Value].Primitives[0];
        var seen = new HashSet<int>();
        var points = new List<(double, double, double)>();
        for (var i = 0; i < primitive.Vertices.Count; i++)
        {
            if (seen.Add(primitive.PointIndices!.Values[i]))
            {
                var p = primitive.Vertices[i].Position;
                points.Add((p.X, p.Y, p.Z));
            }
        }

        return points;
    }

    /// <summary>Row vector times a 3 x 4 matrix (rows of x, y, z, then the translation), in binary64.</summary>
    private static (double X, double Y, double Z) Transform((double X, double Y, double Z) p, double[] m)
    {
        return (p.X * m[0] + p.Y * m[3] + p.Z * m[6] + m[9], p.X * m[1] + p.Y * m[4] + p.Z * m[7] + m[10],
            p.X * m[2] + p.Y * m[5] + p.Z * m[8] + m[11]);
    }

    private static int Class(double d)
    {
        return d switch
        {
            >= -16 and <= 16 => 0,
            > 16 and <= 64 => 1,
            > 64 => 2,
            < -64 => 4,
            _ => 3
        };
    }

    private static bool Open(ShadowkeyZoneMap map, (double X, double Y, double Z) world)
    {
        var column = (int)Math.Floor(world.X / 256);
        var line = (int)Math.Floor(world.Y / 256);
        return column >= 0 && line >= 0 && column < map.Width && line < map.Height && !map.Cell(column, line).IsBlocked;
    }

    /// <summary>
    ///     True when a world point lies off the grid, in a blocked cell, or more than 16 below the engine floor or above
    ///     the ceiling (the Read rule of 0x1001BCAC: cell flag 0x40 bilinear over the ceiling corners, else the s16 at
    ///     +4; PARTIAL in the verdict, so test-only).
    /// </summary>
    private static bool OutsideItsCell(ShadowkeyZoneMap map, IReadOnlyList<ShadowkeyCellPrototype> prototypes,
        (double X, double Y, double Z) world)
    {
        var column = (int)Math.Floor(world.X / 256);
        var line = (int)Math.Floor(world.Y / 256);
        if (column < 0 || line < 0 || column >= map.Width || line >= map.Height)
        {
            return true;
        }

        var cell = map.Cell(column, line);
        var prototype = prototypes[cell.PrototypeIndex];
        var x = (int)world.X;
        var y = (int)world.Y;
        return cell.IsBlocked || world.Z < ShadowkeyFloorQuery.Floor(cell, prototype, x, y) - 16 ||
               world.Z > Ceiling(cell, prototype, x, y) + 16;
    }

    private static int Ceiling(ShadowkeyMapCell cell, ShadowkeyCellPrototype prototype, int x, int y)
    {
        if (!cell.CeilingReferenceIsCorner3)
        {
            return prototype.ReferenceCeiling;
        }

        var c = prototype.CeilingCorners;
        var fx = x & 0xFF;
        var fy = y & 0xFF;
        var a = c[0] + (((c[1] - c[0]) * fx) >> 8);
        var b = c[3] + (((c[2] - c[3]) * fx) >> 8);
        return b + (((a - b) * fy) >> 8);
    }

    /// <summary>The sky's rings by record y: elevation through the node's transform and under the former MeshToZone.</summary>
    private static IEnumerable<(double Game, double Former)> SkyRings(ModelDocument document, System.Numerics.Matrix4x4 sky)
    {
        var mesh = document.Meshes.Single(static m => m.Name.EndsWith(" sky", StringComparison.Ordinal));
        var primitive = mesh.Primitives[0];
        var seen = new HashSet<int>();
        var rings = new SortedDictionary<float, List<(double Height, double Radius, double FormerRadius)>>();
        for (var i = 0; i < primitive.Vertices.Count; i++)
        {
            if (!seen.Add(primitive.PointIndices!.Values[i]))
            {
                continue;
            }

            var p = primitive.Vertices[i].Position;
            var world = System.Numerics.Vector3.Transform(p, sky);
            if (!rings.TryGetValue(p.Y, out var ring))
            {
                ring = [];
                rings.Add(p.Y, ring);
            }

            ring.Add((world.Z, Math.Sqrt((double)world.X * world.X + (double)world.Y * world.Y),
                Math.Sqrt((double)p.X * p.X + (double)p.Z * p.Z)));
        }

        foreach (var (y, ring) in rings)
        {
            var game = Math.Atan2(ring[0].Height, ring.Average(static e => e.Radius)) * 180 / Math.PI;
            var former = Math.Atan2(y, ring.Average(static e => e.FormerRadius)) * 180 / Math.PI;
            yield return (game, former);
        }
    }

    /// <summary>Reads a retail zone through the real directory, as the shell reads a loose <c>.zmp</c>.</summary>
    private static ModelReadResult ReadRetailZone(string root, string stem)
    {
        var source = new FolderAssetSource(root);
        var path = Path.Combine(root, stem + ".zmp");
        var item = new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, stem + ".zmp"), new FileInfo(path).Length, Provenance: path));
        using var input = File.OpenRead(path);
        var context = new ModelReadContext(item, input, new NoCacheScope());
        return new ShadowkeyZoneModelReader().Read(item, context, CancellationToken.None);
    }

    /// <summary>The figures one pass measures.</summary>
    private sealed class Census
    {
        public int Zones { get; set; }

        public int Rows { get; set; }

        public int CameraStarts { get; set; }

        public List<int> CameraStartsPerZone { get; } = [];

        public int ComposedRows { get; set; }

        public int ComposedNodes { get; set; }

        public Dictionary<int, int> StoredAt128 { get; } = new() { [1] = 0, [2] = 0, [7] = 0 };

        public Dictionary<int, int> StoredAt0 { get; } = new() { [1] = 0, [2] = 0, [7] = 0 };

        public int FloatBilinearAt128 { get; set; }

        public int HighestCornerAt128 { get; set; }

        public Dictionary<int, int[]> Heights { get; } = new() { [1] = new int[5], [2] = new int[5], [7] = new int[5] };

        public Dictionary<int, int[]> FormerHeights { get; } =
            new() { [1] = new int[5], [2] = new int[5], [7] = new int[5] };

        public int ThinDoors { get; set; }

        public int DoorsInDoorways { get; set; }

        public int FormerDoorsInDoorways { get; set; }

        public int Stalagmites { get; set; }

        public int StalagmiteVertices { get; set; }

        public int StalagmiteVerticesOutside { get; set; }

        public int StalagmiteVerticesOutsideUntilted { get; set; }

        public int StalagmiteVerticesOutsideFormer { get; set; }

        public int SkyMatrices { get; set; }

        public List<(double Game, double Former)> AzraRings { get; } = [];

        public int Samplers { get; set; }

        public int FilteredSamplers { get; set; }
    }
}

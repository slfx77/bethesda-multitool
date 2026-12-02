using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion Xbox 360 final's packed geometry (OB-X360-PACKED-NIF) on
///     the staged 2006-2-13 build, mounted as production mounts it (<see cref="GameFileSystem.OpenDataFolder" /> on its
///     <c>data</c> folder, which reads the six archives its Oblivion.ini lists), against the 2022-6-18 Steam build's
///     file of the same path (20.0.0.4, user 11). Every number was measured without BMT: by OB-X360-MEASURE, its
///     verifier, the design's read-only Python (OB-X360-PACKED-NIF design/out, a walk of BMT's nif.xml) and the
///     package review's and fix pass's read-only Python (review/scripts, fix/scripts), so the first run is also the
///     check of BMT's measure walk and strict decoder on these files.
/// </summary>
/// <remarks>
///     Floors: the same payloads read big-endian miss the Steam positions by more than 1 on every file (VERIFY: at best
///     210.8 on L1 and 5,853 on L2, non-finite on most), asserted from the payload bytes here; the route-L tangent
///     taken from the upper frame stream misses the Steam +U array (80 to 104 degrees on the measured blocks); a
///     clamped color misses the 21 wrapped components of anvildoormcanim01; the typed halves miss the kept floats.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OblivionXbox360PackedGeometryRetailTests
{
    private const string MeshesArchive = "Oblivion - Meshes.bsa";
    private const string PackedType = "BSPackedAdditionalGeometryData";
    private const string LittleEndian20005 = "20.0.0.5 little-endian";
    private const double HalfFloor = 1.0 / 4096;

    /// <summary>
    ///     The seven NIFs of the meshes archive that are not 20.0.0.5 little-endian, with their header versions (fix
    ///     pass, fix/out/versions.txt: 8,032 entries, 8,025 of them 20.0.0.5 little-endian).
    /// </summary>
    private static readonly string[] OtherVersionMeshes =
    [
        "meshes/creatures/minotaur/minotaurold.nif 10.0.1.2",
        "meshes/creatures/willothewisp/skeleton.nif 20.0.0.4",
        "meshes/marker_arrow.nif 4.0.0.2",
        "meshes/marker_divine.nif 4.0.0.2",
        "meshes/marker_radius.nif 3.3.0.13",
        "meshes/marker_temple.nif 4.0.0.2",
        "meshes/marker_travel.nif 4.0.0.2"
    ];

    /// <summary>
    ///     The model reader types every static packed shape of the named models and reproduces the Steam twin through
    ///     <see cref="NifPackedGeometryComparison" />: positions, normals, UVs and the tangent frame within one half
    ///     ulp, triangles exact, colors within one byte under the X360 order; shrinealtar01's NiAdditionalGeometryData
    ///     shape is inline and compared bit for bit. Two rules belong to this build: the Steam anvildoormcanim01
    ///     carries no tangent frame (no NiBinaryExtraData, no tangent bit), so its console frame is counted uncompared
    ///     on that row only; and a PC color component whose value times 255 rounds above 255 is stored as the
    ///     exporter's wrapped byte, round(c x 255) mod 256 (21 components of anvildoormcanim01 block 79, never
    ///     clamped). Each kept float copy (Has Vertices 1 beside the packed block) equals the twin's floats bit for
    ///     bit. Controls: one position moved by one and by two half ulps fails; the big-endian reading of the payloads
    ///     misses; the wrapped count is pinned (a clamping reader gives 0); the typed halves differ from the kept
    ///     floats somewhere.
    /// </summary>
    [Theory]
    [InlineData("meshes/architecture/bruma/brumabraiser01.nif", "L1", 0, true, 0, 1)]
    [InlineData("meshes/dungeons/chargen/idstairs02.nif", "L1", 0, true, 0, 3)]
    [InlineData("meshes/weapons/steel/longsword.nif", "L2", 0, true, 0, 0)]
    [InlineData("meshes/clutter/ingredogreteeth.nif", "L2", 0, true, 0, 0)]
    [InlineData("meshes/architecture/ships/wreckedcabininterior01.nif", "L1,L2", 0, true, 0, 30)]
    [InlineData("meshes/architecture/anvil/anvildoormcanim01.nif", "L1,L2", 0, false, 21, 3)]
    [InlineData("meshes/dungeons/misc/shrinealtar01.nif", "L1,inline", 1, true, 0, 0)]
    public void StaticModels_ReproduceTheSteamTwins(string relativePath, string layouts, int inlineShapes,
        bool pcHasFrame, int wrappedColors, int keptFloatBlocks)
    {
        ArgumentNullException.ThrowIfNull(layouts);
        var (console, pc) = ReadPair(relativePath);
        var x360 = new Dictionary<string, string> { [BethesdaModelRegistration.PlatformOption] = "x360" };

        var consoleDocument = Read(console, x360, path: relativePath).Document;
        var pcDocument = Read(pc, path: relativePath).Document;
        var result = NifPackedGeometryComparison.Compare(consoleDocument, pcDocument, pc, relativePath, "x360",
            pcCarriesNoFrame: !pcHasFrame, wrapsColorsAboveOne: true);

        TestContext.Current.TestOutputHelper?.WriteLine(result.Summary(relativePath, "x360"));
        Assert.Equal(layouts.Split(',').Order(StringComparer.Ordinal), result.Layouts.Order(StringComparer.Ordinal));
        Assert.Equal(inlineShapes, result.InlineShapes);
        Assert.Equal(wrappedColors, result.Tally.WrappedColorComponents);
        NifPackedGeometryComparison.AssertMovedVertexControl(result, relativePath);
        AssertBigEndianReadingMisses(console, relativePath);
        AssertKeptFloatsEqualTheTwin(console, consoleDocument, pcDocument, relativePath, keptFloatBlocks);
    }

    /// <summary>
    ///     The legacy render route (Assets previews and tiles, Model Tools, the World viewer, <c>render model</c>,
    ///     <c>export nif</c>) draws the same models as their Steam twins: every submesh's positions and UVs within one
    ///     half ulp (floor 2^-12), normals and the frame pair within two, triangles exact, colors within one byte; the
    ///     X360 Tangents (the lower stream) equal the Steam file's +U array wherever the Steam file has one.
    ///     NifGeometryExtractor runs with bindPoseOnly, which drops every node transform (an empty transform map, so
    ///     each shape reads under the identity), so both sides are mesh-local and the tolerance is the local value's.
    ///     A PC route color byte is the PC float clamped to 1 and truncated: where it is 255 and the console byte is
    ///     more than one away, the console holds the wrapped byte (counted and pinned; StaticModels checks its value).
    ///     anvilupperclass01's blocks 43 and 109 carry frame vectors too short for a stream naming by vector length
    ///     (the near miss: that naming draws them without Tangents). Control: on the models where a frame pair is
    ///     compared, the upper stream would miss that array (counted, asserted non-zero).
    /// </summary>
    [Theory]
    [InlineData("meshes/dungeons/chargen/idstairs02.nif", 0)]
    [InlineData("meshes/weapons/steel/longsword.nif", 0)]
    [InlineData("meshes/clutter/gems/topazflawless.nif", 0)]
    [InlineData("meshes/architecture/ships/wreckedcabininterior01.nif", 0)]
    [InlineData("meshes/architecture/anvil/anvildoormcanim01.nif", 21)]
    [InlineData("meshes/architecture/anvil/anvilupperclass01.nif", 0)]
    public void RenderRoute_DrawsTheSteamTwins(string relativePath, int wrappedColors)
    {
        var (console, pc) = ReadPair(relativePath);
        var consoleNif = NifParser.Parse(console);
        var pcNif = NifParser.Parse(pc);
        Assert.NotNull(consoleNif);
        Assert.NotNull(pcNif);
        var consoleModel = NifGeometryExtractor.Extract(console, consoleNif, bindPoseOnly: true);
        var pcModel = NifGeometryExtractor.Extract(pc, pcNif, bindPoseOnly: true);
        Assert.NotNull(consoleModel);
        Assert.NotNull(pcModel);
        Assert.Equal(pcModel.Submeshes.Count, consoleModel.Submeshes.Count);

        var vertices = 0;
        var framePairs = 0;
        var upperMisses = 0;
        var wrapped = 0;
        for (var s = 0; s < pcModel.Submeshes.Count; s++)
        {
            var mine = consoleModel.Submeshes[s];
            var twin = pcModel.Submeshes[s];
            var where = $"{relativePath} submesh {s}";
            Assert.Equal(twin.Positions.Length, mine.Positions.Length);
            Assert.Equal(twin.Triangles, mine.Triangles);
            AssertWithinHalf(mine.Positions, twin.Positions, 1, where, "position");
            vertices += mine.Positions.Length / 3;
            if (twin.UVs is { } uvs)
            {
                AssertWithinHalf(mine.UVs, uvs, 1, where, "uv");
            }

            if (twin.Normals is { } normals)
            {
                AssertWithinHalf(mine.Normals, normals, 2, where, "normal");
            }

            if (twin is { Tangents: { } tangents, Bitangents: { } bitangents })
            {
                AssertWithinHalf(mine.Tangents, tangents, 2, where, "tangent (+U)");
                AssertWithinHalf(mine.Bitangents, bitangents, 2, where, "bitangent (+V)");
                framePairs++;
                upperMisses += MaximumDifference(mine.Bitangents!, tangents) > 0.1 ? 1 : 0;
            }

            if (twin.VertexColors is { } colors)
            {
                Assert.NotNull(mine.VertexColors);
                Assert.Equal(colors.Length, mine.VertexColors.Length);
                for (var i = 0; i < colors.Length; i++)
                {
                    var difference = Math.Abs(colors[i] - mine.VertexColors[i]);
                    if (colors[i] == 255 && difference > 1)
                    {
                        wrapped++;
                        continue;
                    }

                    Assert.True(difference <= 1,
                        $"{where}: color byte {i} console {mine.VertexColors[i]} pc {colors[i]}");
                }
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{relativePath}: {consoleModel.Submeshes.Count} submeshes, {vertices} vertices, {framePairs} frame " +
            $"pairs, {wrapped} wrapped color bytes");
        Assert.True(vertices > 0, $"{relativePath}: no vertex was compared.");
        Assert.Equal(wrappedColors, wrapped);
        Assert.True(framePairs == 0 || upperMisses > 0,
            $"{relativePath}: the upper frame stream matched the Steam +U array on every submesh; the crossed names " +
            "are not discriminated here.");
    }

    /// <summary>
    ///     A skinned model (the hood of robelc01: one NiTriShape, an L3 packed block 6, its skin blocks) is refused by
    ///     name on the render route and kept native with
    ///     <see cref="NifModelCoverage.PackedLittleEndianSkinnedReason" /> by the model reader. Control: a static model
    ///     of the same archive is not refused.
    /// </summary>
    [Fact]
    public void SkinnedModel_IsRefusedByName()
    {
        using var files = OpenConsole();
        const string hoodPath = "meshes/clothes/robelc01/hood.nif";
        var hood = ReadConsole(files, hoodPath);
        var sword = ReadConsole(files, "meshes/weapons/steel/longsword.nif");

        Assert.Equal(NifLittleEndianPackedGeometry.SkinnedRefusal,
            NifLittleEndianPackedGeometry.SkinnedFileRefusal(NifParser.Parse(hood)));
        Assert.Null(NifLittleEndianPackedGeometry.SkinnedFileRefusal(NifParser.Parse(sword)));

        var result = Read(hood, path: hoodPath);
        var row = result.Coverage.GetClassification("block:6");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
        Assert.Equal(NifModelCoverage.PackedLittleEndianSkinnedReason, row.Reason);
    }

    /// <summary>
    ///     Every NIF of the console's meshes archive: 8,032 entries, 8,025 of them 20.0.0.5 little-endian and the seven
    ///     others named with their header versions (<see cref="OtherVersionMeshes" />: two creature files and five
    ///     markers). Of the 8,025, 7,936 walk in NifParser to a block list that tiles the file exactly (its last block
    ///     ends where the footer's Num Roots and roots end it); the 89 others are exactly the files whose type table
    ///     lists NiTriShapeDynamicData or NiTriStripsDynamicData, which nif.xml lacks (design/out/analysis.txt). Fails
    ///     on one file off either way.
    /// </summary>
    [Fact]
    public void EveryMesh_WalksExceptTheDynamicDataFiles()
    {
        using var files = OpenConsole();
        int total = 0, tiled = 0, dynamicFiles = 0;
        var failures = new List<string>();
        var others = new List<string>();
        foreach (var entry in files.EnumerateFiles())
        {
            if (!Path.GetFileName(entry.Source).Equals(MeshesArchive, StringComparison.OrdinalIgnoreCase) ||
                !entry.Path.EndsWith(".nif", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var data = ReadConsole(files, entry.Path);
            var version = HeaderVersion(data);
            if (version != LittleEndian20005)
            {
                others.Add($"{entry.Path.Replace('\\', '/')} {version}");
                continue;
            }

            total++;
            var nif = NifParser.Parse(data);
            var holdsDynamic = nif is not null && (nif.BlockTypeNames.Contains("NiTriShapeDynamicData") ||
                                                   nif.BlockTypeNames.Contains("NiTriStripsDynamicData"));
            dynamicFiles += holdsDynamic ? 1 : 0;
            var tiles = nif is { Blocks.Count: > 0 } && Tiles(data, nif);
            tiled += tiles ? 1 : 0;
            if (tiles == holdsDynamic && failures.Count < 20)
            {
                failures.Add($"{entry.Path}: tiles {tiles}, dynamic data {holdsDynamic}");
            }
        }

        others.Sort(StringComparer.OrdinalIgnoreCase);
        Assert.Empty(failures);
        Assert.Equal(OtherVersionMeshes, others, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(8_025, total);
        Assert.Equal(7_936, tiled);
        Assert.Equal(89, dynamicFiles);
    }

    /// <summary>
    ///     The floor: the packed position halves of every BSPackedAdditionalGeometryData in the file, read big-endian,
    ///     differ from the same halves read little-endian by more than 1 somewhere (or are not finite), so a reader of
    ///     the wrong byte order cannot meet the comparison's tolerance. The payload is located from the block's own
    ///     little-endian fields; the position channel is at offset 0 in L1 and L2.
    /// </summary>
    private static void AssertBigEndianReadingMisses(byte[] console, string relativePath)
    {
        var nif = NifParser.Parse(console);
        Assert.NotNull(nif);
        var worst = 0.0;
        var blocks = 0;
        foreach (var block in nif.Blocks.Where(static candidate => candidate.TypeName == PackedType))
        {
            var span = console.AsSpan(block.DataOffset, block.Size);
            var vertices = (int)BinaryPrimitives.ReadUInt16LittleEndian(span);
            var streams = (int)BinaryPrimitives.ReadUInt32LittleEndian(span[2..]);
            var stride = (int)BinaryPrimitives.ReadUInt32LittleEndian(span[(6 + 12)..]);
            var at = 6 + streams * 25 + 4 + 1 + 4; // Num Blocks, Has Data, Block Size.
            at += 4 + 4 * (int)BinaryPrimitives.ReadUInt32LittleEndian(span[at..]); // Num Blocks, Block Offsets.
            at += 4 + 4 * (int)BinaryPrimitives.ReadUInt32LittleEndian(span[at..]); // Num Data, Data Sizes.
            for (var v = 0; v < vertices; v++)
            {
                for (var c = 0; c < 3; c++)
                {
                    var bits = BinaryPrimitives.ReadUInt16LittleEndian(span[(at + v * stride + c * 2)..]);
                    var little = (double)BitConverter.UInt16BitsToHalf(bits);
                    var big = (double)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReverseEndianness(bits));
                    worst = double.IsFinite(big) ? Math.Max(worst, Math.Abs(big - little)) : double.PositiveInfinity;
                }
            }

            blocks++;
        }

        Assert.True(blocks > 0, $"{relativePath}: no packed block.");
        Assert.True(worst > 1.0, $"{relativePath}: the big-endian reading is within {worst} of the little-endian one.");
    }

    /// <summary>
    ///     Each data block the model reader records with inlineVerticesBesidePacked (Has Vertices 1 beside its packed
    ///     block) stores floats equal to the Steam twin's positions bit for bit, read here from the data block itself
    ///     (Group ID, Num Vertices, Keep Flags, Compress Flags and Has Vertices, then the floats). Near miss: the typed
    ///     halves differ from the kept floats on at least one component of the file, so a check of the halves fails.
    /// </summary>
    private static void AssertKeptFloatsEqualTheTwin(byte[] console, ModelDocument consoleDocument,
        ModelDocument pcDocument, string relativePath, int expectedBlocks)
    {
        var nif = NifParser.Parse(console);
        Assert.NotNull(nif);
        var consoleShapes = NifPackedGeometryComparison.Shapes(consoleDocument);
        var pcShapes = NifPackedGeometryComparison.Shapes(pcDocument);
        var blocks = new HashSet<int>();
        var halvesDiffer = 0;
        for (var ordinal = 0; ordinal < consoleShapes.Count; ordinal++)
        {
            var (primitive, payload) = consoleShapes[ordinal];
            if (!((bool?)payload["inlineVerticesBesidePacked"] ?? false))
            {
                continue;
            }

            var dataBlock = (int)payload["dataBlock"]!;
            if (!blocks.Add(dataBlock))
            {
                continue;
            }

            var reference = pcShapes[ordinal].Primitive;
            var at = nif.Blocks[dataBlock].DataOffset + 9;
            Assert.True(console[at - 1] == 1, $"{relativePath}: data block {dataBlock} has no Has Vertices 1 at +8.");
            Assert.Equal(reference.Vertices.Count, primitive.Vertices.Count);
            for (var v = 0; v < primitive.Vertices.Count; v++)
            {
                for (var c = 0; c < 3; c++)
                {
                    var stored = BinaryPrimitives.ReadSingleLittleEndian(console.AsSpan(at + (v * 3 + c) * 4));
                    var twin = Component(reference.Vertices[v].Position, c);
                    Assert.True(BitConverter.SingleToUInt32Bits(stored) == BitConverter.SingleToUInt32Bits(twin),
                        $"{relativePath}: data block {dataBlock} vertex {v} component {c} kept float {stored:R}, " +
                        $"twin {twin:R}");
                    halvesDiffer += stored != Component(primitive.Vertices[v].Position, c) ? 1 : 0;
                }
            }
        }

        Assert.Equal(expectedBlocks, blocks.Count);
        Assert.True(expectedBlocks == 0 || halvesDiffer > 0,
            $"{relativePath}: the typed halves equal every kept float; the floats are not discriminated here.");

        static float Component(Vector3 vector, int component) => component switch
        {
            0 => vector.X,
            1 => vector.Y,
            _ => vector.Z
        };
    }

    /// <summary>
    ///     The header's version text (after "Version "), with " little-endian" appended for a 20.0.0.5 file whose
    ///     endian byte (the fifth byte after the header line) is 1.
    /// </summary>
    private static string HeaderVersion(byte[] data)
    {
        var newline = Array.IndexOf(data, (byte)'\n');
        var line = newline < 0 ? string.Empty : Encoding.ASCII.GetString(data, 0, newline);
        var at = line.LastIndexOf("Version ", StringComparison.Ordinal);
        var version = at < 0 ? line : line[(at + "Version ".Length)..];
        return version == "20.0.0.5" && newline + 5 < data.Length && data[newline + 5] == 1
            ? LittleEndian20005
            : version;
    }

    /// <summary>True when the last block ends where the footer (Num Roots, then the roots) ends the file.</summary>
    private static bool Tiles(byte[] data, NifInfo nif)
    {
        var last = nif.Blocks[^1];
        var end = last.DataOffset + last.Size;
        if (end < 0 || end > data.Length - 4)
        {
            return false;
        }

        var roots = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(end));
        return roots <= (uint)(data.Length / 4) && end + 4 + 4 * (long)roots == data.Length;
    }

    private static void AssertWithinHalf(float[]? console, float[] pc, int ulps, string where, string channel)
    {
        Assert.True(console is not null, $"{where}: no console {channel}s.");
        Assert.Equal(pc.Length, console.Length);
        for (var i = 0; i < pc.Length; i++)
        {
            var tolerance = Math.Max(HalfUlp(pc[i]), HalfFloor) * ulps;
            Assert.True(Math.Abs(console[i] - pc[i]) <= tolerance,
                $"{where}: {channel} component {i} console {console[i]:R} pc {pc[i]:R} (tolerance {tolerance:R})");
        }
    }

    /// <summary>
    ///     One binary16 ulp at the magnitude of <paramref name="value" /> (2^-24 below the normal range).
    /// </summary>
    private static double HalfUlp(float value)
    {
        var magnitude = Math.Abs((double)value);
        return magnitude < 1.0 / 16384 ? Math.Pow(2, -24) : Math.Pow(2, Math.Floor(Math.Log2(magnitude)) - 10);
    }

    private static double MaximumDifference(float[] a, float[] b)
    {
        var worst = 0.0;
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
        }

        return worst;
    }

    private static (byte[] Console, byte[] Pc) ReadPair(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        using var files = OpenConsole();
        var console = ReadConsole(files, relativePath);
        var pc = BuildDataFixtures.Read(BuildDataFixtures.OblivionPcData + "/" + relativePath);
        return (console, pc.Data);
    }

    private static byte[] ReadConsole(LayeredGameFileSystem files, string path)
    {
        var read = files.TryReadAllBytesBounded(path, BuildDataFixtureResolver.MaximumFixtureBytes);
        Assert.NotNull(read);
        return read.Data;
    }

    /// <summary>
    ///     The console's data folder, archives only, as production mounts it (the six its Oblivion.ini lists).
    /// </summary>
    private static LayeredGameFileSystem OpenConsole()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.OblivionX360Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("The Oblivion Xbox 360 build (2006-2-13)"));
        return GameFileSystem.OpenDataFolder(Path.Combine(Path.GetFullPath(build), "data"), includeLooseFiles: false);
    }
}

using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Hop A3 (plan section 6, slice 3) on PC little-endian retail meshes: for every submesh the existing extractor
///     returns in bind pose (<see cref="NifGeometryExtractor.Extract" /> with <c>bindPoseOnly</c>, which applies no node
///     transform and no skinning), the reader's primitive for the same geometry block
///     (<see cref="RenderableSubmesh.SourceBlockIndex" />) must match bit for bit: positions, authored normals, UV set 0
///     and triangles. The reader shares no code with the oracle (<see cref="NifStripTriangulator" /> re-implements the
///     strip rule), so agreement is evidence, not a tautology.
/// </summary>
/// <remarks>
///     <para>
///         The oracle's documented differences are handled explicitly, never by loosening the comparison. It returns no
///         submesh for hidden shapes, shapes under a RootCollisionNode, particle emitter volumes, gore and editor-helper
///         names, BSShader-era shapes without a texture-bearing property, inactive NiSwitchNode children, embedded
///         "_lod" shapes beside non-LOD siblings, unsupported refraction helpers, and BSSegmentedTriShape (not in its
///         shape table); NiVisController-hidden subtrees are excluded only when a caller passes them, and none is passed
///         here. Such reader-only geometry is counted, not compared. It recomputes normals a block does not store, so
///         normals are compared only where the reader says Authored. It bakes a NiTexturingProperty texture transform
///         into the UVs, so UVs are compared only for shapes without one. It keeps list triangles that repeat an index,
///         which the reader drops and counts, so its list is filtered by that rule here and the drop count must equal
///         what the filter removed.
///     </para>
///     <para>
///         The fixed list covers strips (tincan01, nvbungalow01 with its non-finite colors), a list with a repeated-index
///         triangle (combat armor go.nif), a skinned shape (upperbody), a landscape LOD block with NiAdditionalGeometryData
///         and stitching triangles, and two geometry-morph meshes (a flag and an effect with NiTexturingProperty).
///     </para>
///     <para>
///         Each file is read from the unpacked PC final tree when it is present, else from the Steam final build's
///         archives (<see cref="GameFileSystem.OpenDataFolder" />); the pinned SHA-256 proves both are the same bytes.
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifModelGeometryOracleTests
{
    private const string LooseDataDirectory = "Unpacked_Builds/PC_Final_Unpacked/Data";
    private const string ArchiveDataDirectory = "Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data";

    [Theory]
    [InlineData("meshes/clutter/junk/tincan01.nif",
        "e928406fde567a4c933a0f9cb5344b7f5e9f70e66b76a2c65b45fc4e62d79bf1")]
    [InlineData("meshes/architecture/generic/nvbungalow01.nif",
        "9cfa9ab003988dd45a18e99c5f2707938fb0cf07f1c21011bf29bc64abad4b65")]
    [InlineData("meshes/armor/combatarmor/m/go.nif",
        "e2f65599cd9f64558afab1f1bf53312421c48309d1c22414c93b74336d9e7b52")]
    [InlineData("meshes/characters/_male/upperbody.nif",
        "65064044aaa4b2ee40d720921e633e57e25e4b9118e01b3f90f94ce83b73ac1a")]
    [InlineData("meshes/landscape/lod/bouldercityworld/bouldercityworld.level4.x-2.y-1.nif",
        "dff90470c9d74245015950eba73dc4b974a551f13038aceaa8d9bf4e0c247459")]
    [InlineData("meshes/clutter/flags/nv_ncr_flag.nif",
        "6118b65095d24b1435954a42d93e2fb75edc326f51605e2acf0f61442efad5fe")]
    [InlineData("meshes/effects/explosionsplash.nif",
        "063b2f50d3aa91b8bbda5e9f545c4bc583bbbd11ac80fb05e440bd7f1b9f54e9")]
    public void Geometry_MatchesTheBindPoseExtractor_BitForBit(string relativePath, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var bytes = ReadFixture(relativePath);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));

        var document = Read(bytes, path: relativePath).Document;
        SceneValidation.ValidateStructure(document);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.False(nif.IsBigEndian);
        var oracle = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(bytes, nif, bindPoseOnly: true));
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), nif, bytes);
        var primitives = PrimitivesByGeometryBlock(document);

        var compared = 0;
        var uvsSkipped = 0;
        (RenderableSubmesh Submesh, ScenePrimitive Primitive)? first = null;
        foreach (var submesh in oracle.Submeshes)
        {
            var block = submesh.SourceBlockIndex;
            var expectedTriangles = WithoutRepeatedIndices(submesh.Triangles, out var repeated);
            if (!primitives.TryGetValue(block, out var entry))
            {
                Assert.True(expectedTriangles.Count == 0,
                    $"{relativePath}: the oracle extracts block {block} but the reader emitted no primitive for it.");
                continue;
            }

            var (primitive, payload) = entry;
            var where = $"{relativePath} block {block}";
            Assert.Null(FirstMismatch(submesh.Positions, primitive.Vertices.Select(v => v.Position).ToList(), where));
            if (primitive.NormalProvenance?.Kind == SceneNormalProvenanceKind.Authored)
            {
                Assert.NotNull(submesh.Normals);
                Assert.Null(FirstMismatch(submesh.Normals, primitive.Vertices.Select(v => v.Normal).ToList(), where));
            }

            if (HasTexturingProperty(decoder, nif, block))
            {
                uvsSkipped++;
            }
            else if (submesh.UVs is null)
            {
                Assert.Equal(0, (int)payload["uvSets"]!);
            }
            else
            {
                Assert.Null(FirstUvMismatch(submesh.UVs, primitive, where));
            }

            Assert.Equal(expectedTriangles, primitive.Indices);
            if ((string?)payload["triangles"]!["form"] == "list")
            {
                Assert.Equal(repeated, (int)payload["triangles"]!["droppedRepeatedIndex"]!);
            }

            first ??= (submesh, primitive);
            compared++;
        }

        Assert.True(compared > 0, $"{relativePath}: no geometry block was compared.");
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{relativePath}: {compared} geometry block(s) compared ({uvsSkipped} without UVs: texture transform), " +
            $"{primitives.Count - compared} reader-only; oracle {oracle.Submeshes.Count} submesh(es)."));

        // Control: moving one reader vertex by a single ulp is detected by the same comparison.
        var (controlSubmesh, controlPrimitive) = first!.Value;
        var moved = controlPrimitive.Vertices.Select(v => v.Position).ToList();
        moved[^1] = moved[^1] with { X = MathF.BitIncrement(moved[^1].X) };
        Assert.NotNull(FirstMismatch(controlSubmesh.Positions, moved, "control"));
    }

    /// <summary>Reads a fixture from the unpacked tree, else from the Steam final build's archives.</summary>
    private static byte[] ReadFixture(string relativePath)
    {
        if (RealAssetPaths.SampleDirectory(LooseDataDirectory) is { } loose &&
            File.Exists(Path.Combine(loose, relativePath)))
        {
            return File.ReadAllBytes(Path.Combine(loose, relativePath));
        }

        var data = RealAssetPaths.SampleDirectory(ArchiveDataDirectory);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage(ArchiveDataDirectory));
        using var files = GameFileSystem.OpenDataFolder(data);
        var bytes = files.TryReadAllBytes(relativePath);
        Assert.True(bytes is not null, $"The named retail fixture is missing from {data}: {relativePath}");
        return bytes;
    }

    /// <summary>
    ///     The reader's primitive and its native facts per geometry block, from the bmt.nif.primitive rows. A geometry
    ///     placed under parents with different effective materials has one primitive per material (slice 5); they share
    ///     the geometry block's streams, so the first stands for all of them here.
    /// </summary>
    private static Dictionary<int, (ScenePrimitive Primitive, JsonObject Payload)> PrimitivesByGeometryBlock(
        ModelDocument document)
    {
        var result = new Dictionary<int, (ScenePrimitive, JsonObject)>();
        foreach (var row in Rows(document, NifModelGeometryReader.PrimitiveKind))
        {
            var payload = JsonNode.Parse(row.PayloadJson)!.AsObject();
            var mesh = row.Target.Index!.Value;
            result.TryAdd((int)payload["geometryBlock"]!, (document.Meshes[mesh].Primitives[0], payload));
        }

        return result;
    }

    /// <summary>True when the shape's own property list holds a NiTexturingProperty (the oracle bakes its transform).</summary>
    private static bool HasTexturingProperty(NifBlockDecoder decoder, NifInfo nif, int shape)
    {
        var root = decoder.Decode(shape, NifDecodeMode.Tolerant).Root;
        if (!root.TryGet("Properties", out var value) || value is not NifArrayValue properties)
        {
            return false;
        }

        return properties.Items.OfType<NifRefValue>().Any(reference =>
            !reference.IsNone && (uint)reference.Index < (uint)nif.Blocks.Count &&
            nif.Blocks[reference.Index].TypeName == "NiTexturingProperty");
    }

    /// <summary>The oracle's triangles minus those repeating an index (the reader's list rule), and how many that removed.</summary>
    private static List<int> WithoutRepeatedIndices(ushort[] triangles, out int repeated)
    {
        var kept = new List<int>(triangles.Length);
        repeated = 0;
        for (var t = 0; t + 2 < triangles.Length; t += 3)
        {
            int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
            if (a == b || b == c || a == c)
            {
                repeated++;
                continue;
            }

            kept.Add(a);
            kept.Add(b);
            kept.Add(c);
        }

        return kept;
    }

    /// <summary>The first component whose bits differ, or a count difference, described; null when all match.</summary>
    private static string? FirstMismatch(float[] expected, IReadOnlyList<Vector3> actual, string where)
    {
        if (expected.Length != actual.Count * 3)
        {
            return $"{where}: the oracle has {expected.Length / 3} elements, the reader {actual.Count}.";
        }

        for (var i = 0; i < actual.Count; i++)
        {
            float[] components = [actual[i].X, actual[i].Y, actual[i].Z];
            for (var c = 0; c < 3; c++)
            {
                if (BitConverter.SingleToUInt32Bits(expected[i * 3 + c]) !=
                    BitConverter.SingleToUInt32Bits(components[c]))
                {
                    return string.Create(CultureInfo.InvariantCulture,
                        $"{where}: element {i} component {c}: oracle {expected[i * 3 + c]:R}, reader {components[c]:R}.");
                }
            }
        }

        return null;
    }

    private static string? FirstUvMismatch(float[] expected, ScenePrimitive primitive, string where)
    {
        if (expected.Length != primitive.Vertices.Count * 2)
        {
            return $"{where}: the oracle has {expected.Length / 2} UVs, the reader {primitive.Vertices.Count}.";
        }

        for (var i = 0; i < primitive.Vertices.Count; i++)
        {
            var uv = primitive.Vertices[i].TexCoord;
            if (BitConverter.SingleToUInt32Bits(expected[i * 2]) != BitConverter.SingleToUInt32Bits(uv.X) ||
                BitConverter.SingleToUInt32Bits(expected[i * 2 + 1]) != BitConverter.SingleToUInt32Bits(uv.Y))
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{where}: UV {i}: oracle ({expected[i * 2]:R}, {expected[i * 2 + 1]:R}), reader ({uv.X:R}, {uv.Y:R}).");
            }
        }

        return null;
    }
}

using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;
using S = BethesdaMultitool.Tests.Helpers.SyntheticOblivionXboxPackedNif;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>
///     The legacy render route (Explore &gt; Assets previews and tiles, Model Tools, the World viewer, <c>render
///     model</c>, <c>export nif</c>) on the Oblivion Xbox 360 final's form (OB-X360-PACKED-NIF): NifSubmeshExtractor
///     fills a little-endian 20.0.0.5 shape's streams from the L1 or L2 packed block its data names, each channel at
///     the layout's own offset, the frame pair under the names <see cref="NifOblivionTangentExtraReader" /> gives a PC
///     file's (the lower stream, +U, is Tangents), the colors from the stored A, R, G, B; a skinned file is refused by
///     name in the Assets route and by <c>export nif</c>, and Model Tools' Render PNG draws nothing for it (the CLI
///     <c>render</c> route: <c>RenderNifSkinnedRefusalTests</c>).
/// </summary>
/// <remarks>
///     The files are hand-laid by <c>SyntheticOblivionXboxPackedNif</c>. Near misses: a big-endian reading of the same
///     bytes gives about 3.7e-6 for the first position component; the uncrossed names put +Y in Tangents; the stored
///     color bytes taken as R, G, B, A differ from the expected colors on every vertex; a UV-set count from Data Flags
///     bit 0 alone reads the Additional Data ref 48 bytes early on a shape with two sets and draws nothing; a stream
///     naming by vector length drops a short frame pair and names a short normal's lower frame stream the normal; L3
///     and L4 blocks draw nothing here; the same file without NiSkinInstance in its type table is not refused.
/// </remarks>
public sealed class NifSubmeshExtractorLittleEndianPackedTests : IDisposable
{
    private static readonly ushort[] OneTriangle = [0, 1, 2];
    private static readonly float[] Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f];
    private static readonly float[] LowerStreams = [1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f];
    private static readonly float[] UpperStreams = [0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-ob-x360-packed-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     NiTriShapeData and NiTriStripsData read the packed channels; Data Flags bits 6 to 11 (nif.xml's Havok
    ///     Material, set on thousands of retail blocks) leave the UV-set count, and so the Additional Data ref, where
    ///     it was; inline UV sets (Data Flags &amp; 63 of them) and inline normals are stepped over to the ref, and the
    ///     packed channels replace them (anvildoormcanim01's 128-vertex L2 block keeps both, Data Flags 0x0001).
    /// </summary>
    [Theory]
    [InlineData("L1", false, 0, false)]
    [InlineData("L2", true, 0, false)]
    [InlineData("L1", true, 0x0FC0, false)]
    [InlineData("L1", false, 0x0002, false)]
    [InlineData("L2", false, 0x01C1, true)]
    [InlineData("L2", true, 0x01C1, true)]
    public void PackedChannels_FillTheSubmesh(string layout, bool strips, int dataFlags, bool inlineNormals)
    {
        var bytes = S.Build(layout, strips, dataFlags: (ushort)dataFlags, inlineNormals: inlineNormals);

        var submesh = Extract(bytes);

        Assert.NotNull(submesh);
        Assert.Equal(S.Positions, submesh.Positions);
        Assert.NotEqual(S.ReadBigEndian(S.Positions[0]), submesh.Positions[0]);
        Assert.Equal(OneTriangle, submesh.Triangles);
        Assert.Equal(Normals, submesh.Normals);
        Assert.Equal(S.Uvs, submesh.UVs);
        Assert.Equal(LowerStreams, submesh.Tangents);
        Assert.Equal(UpperStreams, submesh.Bitangents);
        Assert.NotEqual(UpperStreams, submesh.Tangents);
        if (layout == "L1")
        {
            Assert.Equal(S.ColorsRgba, submesh.VertexColors);
            Assert.NotEqual(S.StoredColors.SelectMany(static color => color).ToArray(), submesh.VertexColors);
        }
        else
        {
            Assert.Null(submesh.VertexColors);
        }
    }

    /// <summary>
    ///     Every channel is read at the layout's own offset, whatever its vectors' lengths: a normal or a frame pair of
    ///     length sqrt(0.5) keeps its channel. Near miss: naming the streams by the average length of the first ten
    ///     vectors (0.9 to 1.1) leaves the short frame pair out (73 retail static blocks, anvilupperclass01 blocks 43
    ///     and 109 among them) and, beside a short normal, takes the lower frame stream for the normal.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void NonUnitVectors_KeepTheirChannels(bool shortNormal, bool shortFrame)
    {
        var normal = shortNormal ? S.ShortNormal : S.Normal;
        var lower = shortFrame ? S.ShortLower : S.Lower;
        var upper = shortFrame ? S.ShortUpper : S.Upper;

        var submesh = Extract(S.Build("L1", normal: normal, lower: lower, upper: upper));

        Assert.NotNull(submesh);
        Assert.Equal(S.ForEveryVertex(normal), submesh.Normals);
        Assert.Equal(S.ForEveryVertex(lower), submesh.Tangents);
        Assert.Equal(S.ForEveryVertex(upper), submesh.Bitangents);
    }

    /// <summary>
    ///     A block that keeps a float copy beside the packed block draws the packed halves, as the model reader types
    ///     them. Near miss: the copy is the halves plus 1/1024.
    /// </summary>
    [Fact]
    public void FloatCopy_ThePackedHalvesAreDrawn()
    {
        var copy = S.Positions.Select(static value => value + 1f / 1024).ToArray();

        var submesh = Extract(S.Build("L1", inlineVertices: copy));

        Assert.NotNull(submesh);
        Assert.Equal(S.Positions, submesh.Positions);
        Assert.NotEqual(copy, submesh.Positions);
    }

    /// <summary>
    ///     Only the static layouts are read: an L3 or L4 block leaves the shape without vertices, so nothing is drawn.
    ///     Control: the same shape over L1 draws (<see cref="PackedChannels_FillTheSubmesh" />).
    /// </summary>
    [Fact]
    public void SkinnedLayout_DrawsNothing()
    {
        Assert.Null(Extract(S.Build("L3")));
        Assert.Null(Extract(S.Build("L4")));
        Assert.NotNull(Extract(S.Build("L1")));
    }

    /// <summary>
    ///     The identity the rule reads is exact: 20.0.0.5, user 11, BS 11, little-endian; any field off is not.
    /// </summary>
    [Theory]
    [InlineData(0x14000005u, 11u, 11u, false, true)]
    [InlineData(0x14000004u, 11u, 11u, false, false)]
    [InlineData(0x14000005u, 10u, 11u, false, false)]
    [InlineData(0x14000005u, 11u, 34u, false, false)]
    [InlineData(0x14000005u, 11u, 11u, true, false)]
    public void Identity_IsExact(uint version, uint user, uint bs, bool bigEndian, bool expected)
    {
        var nif = new NifInfo { BinaryVersion = version, UserVersion = user, BsVersion = bs, IsBigEndian = bigEndian };

        Assert.Equal(expected, NifLittleEndianPackedGeometry.IsOblivionXboxIdentity(nif));
    }

    /// <summary>
    ///     A file whose header lists NiSkinInstance beside the packed type is refused by name: the rule, the Assets
    ///     route, whose tile and pane show the sentence, and <c>export nif</c>, which fails with it. Control: the same
    ///     file without NiSkinInstance in its table is not refused, previews its static shape from the packed halves
    ///     and parses for export.
    /// </summary>
    [Fact]
    public void SkinnedHeader_IsRefusedByName_InTheAssetsRoute()
    {
        var skinned = S.Build(listSkinInstance: true);
        var plain = S.Build();
        Assert.Equal(NifLittleEndianPackedGeometry.SkinnedRefusal,
            NifLittleEndianPackedGeometry.SkinnedFileRefusal(NifParser.Parse(skinned)));
        Assert.Null(NifLittleEndianPackedGeometry.SkinnedFileRefusal(NifParser.Parse(plain)));

        File.WriteAllBytes(Path.Combine(_root, "skinned.nif"), skinned);
        File.WriteAllBytes(Path.Combine(_root, "plain.nif"), plain);
        using var session = AssetBrowseSession.OpenFolder(_root);
        var refused = Assert.Single(session.Root.Children, static node => node.Name == "skinned.nif");
        var failure = Assert.Throws<InvalidDataException>(() => AssetNifPreviewSource.Load(session, refused,
            TestContext.Current.CancellationToken));
        Assert.Equal(NifLittleEndianPackedGeometry.SkinnedRefusal, failure.Message);

        var shown = Assert.Single(session.Root.Children, static node => node.Name == "plain.nif");
        var prepared = AssetNifPreviewSource.Load(session, shown, TestContext.Current.CancellationToken);
        Assert.Null(prepared.Refusal);
        var part = Assert.Single(Assert.IsType<BethesdaViewerScene>(prepared.Scene).MeshParts);
        Assert.Equal(S.Positions, part.Submesh.Positions);

        Assert.False(NifExportSceneAssembly.TryParseForExport(skinned, out _, out _, out var exportError));
        Assert.Equal(NifLittleEndianPackedGeometry.SkinnedRefusal, exportError);
        Assert.True(NifExportSceneAssembly.TryParseForExport(plain, out _, out _, out _));
    }

    /// <summary>
    ///     Model Tools' Render PNG (<see cref="NifBrowserService" />.RenderPng) gives no image for a skinned file,
    ///     whose viewer load states the sentence. Near miss: without the refusal the skinned file's L1 shape is drawn
    ///     (any projection wider than 0.001 gives a sprite). Control: the same file without NiSkinInstance in its
    ///     table renders.
    /// </summary>
    [Fact]
    public void SkinnedHeader_RendersNoPng_InModelTools()
    {
        // The service discovers texture sources from the selected folder's parent: both belong to this fixture.
        var meshes = Directory.CreateDirectory(Path.Combine(_root, "meshes")).FullName;
        using var service = NifBrowserService.CreateFromDirectory(meshes, []);

        Assert.Null(service.RenderPng(S.Build(listSkinInstance: true), "skinned.nif", 64, 90f, 30f));
        Assert.NotNull(service.RenderPng(S.Build(), "plain.nif", 64, 90f, 30f));
    }

    private static RenderableSubmesh? Extract(byte[] bytes)
    {
        var nif = NifParser.Parse(bytes);
        Assert.NotNull(nif);
        Assert.Equal(4, nif.Blocks.Count);
        return NifSubmeshExtractor.ExtractSubmesh(bytes, nif, S.ShapeBlock, S.DataBlock,
            new Dictionary<int, Matrix4x4>());
    }
}

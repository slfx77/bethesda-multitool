using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>
///     FIRE-1 retail pins (TestOutput/oblivion-fire-billboards-20261026): the flame cards BMT already draws take
///     Oblivion.exe's lighting-mode-0 route (part A), their DRAW_BOTH stencils read as authored (part B) and their
///     billboards face in the node frame (part C). Expected values were measured by the design's own nif.xml readers
///     over the verifier's measure walk (design/out/d06_pin_values.txt, d01g, d01h, d11) and re-read by the binding
///     verifier (verify-rules/out/r_pins.txt), independently of BMT's C#. Each NIF is first checked against its
///     SHA-256, so a different build skips instead of failing; the archive is the Steam install's.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OblivionFireBillboardRetailTests
{
    private const string FireTorchLargeSha256 = "04CA6B1B95CE1E0AB39909BB752DB7D0E8BDC57511DC046F25942686E1492A32";
    private const string FireOpenSmallSha256 = "11D04958C82216E0486066CA100A4451D7BDA04CDAE7665890CE9BC42B73F07F";
    private const string FireTorchSmallSha256 = "C7661274A37EC8B34F7B70DDFDAE57CD651A3D83A0580244830210122B16B1EC";
    private const string FxLightBeam02Sha256 = "0059B1223A5A05E0719E1793BB7846925B316842D9BFDA6244AF7377226322E5";

    private static readonly string? OblivionMeshes =
        RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Meshes.bsa");

    private static readonly string? ShiveringIslesMeshes =
        RealAssetPaths.SteamGameFile("Oblivion", @"Data\DLCShiveringIsles - Meshes.bsa");

    // The 25 visible lighting-mode-0 cards of the 11 Fire\ meshes with shapes (design d01g, d01h; SHA-256 measured
    // from Oblivion - Meshes.bsa of the 2022-6-18 Steam build): route by vertex mode, DRAW_BOTH where a stencil is
    // listed. At HEAD 0 of 25 were emissive and 0 of 25 double-sided.
    private static readonly FireMesh[] FireMeshes =
    [
        new(@"meshes\fire\firearcanemedium01.nif", "21E1AC7CE509A27F2BF6B0A5B98C02E60EF4F41EAF0E36CA8CE3D28C8A21DC93",
        [
            new(58, "FireArcaneMedium01:0", NifLegacyEmissiveSource.MaterialEmissive, true),
            new(90, "FireArcaneMedium01:1", NifLegacyEmissiveSource.MaterialEmissive, true),
            new(93, "FireArcaneMedium01:2", NifLegacyEmissiveSource.MaterialEmissive, true)
        ]),
        new(@"meshes\fire\firecandleflame.nif", "B48AC885CC1C4427D5E7FB00912719034465248D07551293DFBD299674DFDD4D",
        [
            // Billboard block 2, byte 1018: 17 B7 51 38. The census rounded this authored offset to zero.
            new(28, "FireCandleFlame:0", NifLegacyEmissiveSource.MaterialEmissive, true, 0.00005f)
        ]),
        new(@"meshes\fire\fireopenlarge.nif", "977CE811D8D868A68CA86A3C09A5EB56D4C79DDAAF8A4A1C36F47BB6CD6ACF57",
        [
            new(97, "FireOpenLarge:0", NifLegacyEmissiveSource.VertexColors, false),
            new(127, "FireOpenLarge:1", NifLegacyEmissiveSource.VertexColors, false),
            new(134, "FireOpenLarge:2", NifLegacyEmissiveSource.VertexColors, true)
        ]),
        new(@"meshes\fire\fireopenlargesmoke.nif", "F2D40CF905CB849DBF6912426FCA73C9753C9B2E56C8A940B0F8C390083DA4BA",
        [
            new(139, "FireOpenLargeSmoke:0", NifLegacyEmissiveSource.VertexColors, false),
            new(169, "FireOpenLargeSmoke:1", NifLegacyEmissiveSource.VertexColors, false),
            new(176, "FireOpenLargeSmoke:2", NifLegacyEmissiveSource.VertexColors, true)
        ]),
        new(@"meshes\fire\fireopenmedium.nif", "C9269935DA6029754C622E3EE04D3DB9FCED0A93B1E07D00DFF573EEF76D96E4",
        [
            new(81, "FireOpenMedium:0", NifLegacyEmissiveSource.VertexColors, true),
            new(112, "FireOpenMedium:1", NifLegacyEmissiveSource.VertexColors, true),
            new(119, "FireOpenMedium:2", NifLegacyEmissiveSource.VertexColors, true),
            new(136, "FireOpenMedium:4", NifLegacyEmissiveSource.VertexColors, true)
        ]),
        new(@"meshes\fire\fireopenmediumsmoke.nif", "872E9F53CB2DDC03B81412D612F2C810015C73BB68DB1F0A55D2C4E0D4E1FDB7",
        [
            new(103, "FireOpenMediumSmoke:0", NifLegacyEmissiveSource.VertexColors, false),
            new(133, "FireOpenMediumSmoke:1", NifLegacyEmissiveSource.VertexColors, false),
            new(140, "FireOpenMediumSmoke:2", NifLegacyEmissiveSource.VertexColors, true),
            new(158, "FireOpenMediumSmoke:4", NifLegacyEmissiveSource.VertexColors, true)
        ]),
        new(@"meshes\fire\fireopensmall.nif", FireOpenSmallSha256,
        [
            new(81, "FireOpenSmall:0", NifLegacyEmissiveSource.VertexColors, true),
            new(112, "FireOpenSmall:2", NifLegacyEmissiveSource.VertexColors, true)
        ]),
        new(@"meshes\fire\fireopensmallsmoke.nif", "F3BE5FEE9047BAA669A660D887D7F8DAB98127A22B3DE3185D7313B617CC40F9",
        [
            new(102, "FireOpenSmallSmoke:0", NifLegacyEmissiveSource.VertexColors, true),
            new(133, "FireOpenSmallSmoke:2", NifLegacyEmissiveSource.VertexColors, true)
        ]),
        new(@"meshes\fire\firetorchlarge.nif", FireTorchLargeSha256,
        [
            new(64, "FireTorchLarge:0", NifLegacyEmissiveSource.MaterialEmissive, true)
        ]),
        new(@"meshes\fire\firetorchlargesmoke.nif", "71B5E250F6145E9B4E6D9B27DEBD6F9068E1606EAC157952D31478BF6AEF59B1",
        [
            new(85, "FireTorchLargeSmoke:0", NifLegacyEmissiveSource.MaterialEmissive, true)
        ]),
        new(@"meshes\fire\firetorchsmall.nif", FireTorchSmallSha256,
        [
            new(67, "FireTorchSmall:0", NifLegacyEmissiveSource.MaterialEmissive, false)
        ])
    ];

    public OblivionFireBillboardRetailTests()
    {
        BucketBTestGuard.SkipUnlessEnabled();
    }

    // P1: vertex color [89] (vertex mode 0, lighting mode 0), material [90] emissive (1, 1, 1), stencil [91] stores
    // Draw Mode 3 as its last u32 (the old u16 read 0x0400, bits 10-11 = 1), billboard [2] stores u16 1.
    [Fact]
    public void FireTorchLarge_CardIsMaterialEmissiveDoubleSidedAndFacesInItsNodeFrame()
    {
        var model = ExtractWorldView(ReadNif(OblivionMeshes, @"meshes\fire\firetorchlarge.nif", FireTorchLargeSha256));

        Assert.DoesNotContain(model.Submeshes, static sub => sub.SourceBlockIndex == 12); // EditorMarker:0
        var card = Card(model, 64, "FireTorchLarge:0");
        Assert.True(card.IsEmissive);
        Assert.Equal(NifLegacyEmissiveSource.MaterialEmissive, card.LegacyEmissiveSource);
        Assert.Equal((1f, 1f, 1f), card.EmissiveColor);
        Assert.False(card.UseVertexColors);
        Assert.True(card.IsDoubleSided);
        Assert.Equal(NifBillboardMode.RotateAboutUp, card.BillboardMode);
        AssertIdentityFrame(card);
        Assert.Equal(Vector3.One, Decode(card).SpecularColor);
    }

    // P2: vertex color [27] (vertex mode 1, lighting mode 0) on both cards, stencil [110], root billboard [0] u16 1.
    [Fact]
    public void FireOpenSmall_CardsTakeTheVertexColorRouteAndTheGroundGlowLiesFlat()
    {
        var model = ExtractWorldView(ReadNif(OblivionMeshes, @"meshes\fire\fireopensmall.nif", FireOpenSmallSha256));

        foreach (var (block, name) in new[] { (81, "FireOpenSmall:0"), (112, "FireOpenSmall:2") })
        {
            var card = Card(model, block, name);
            Assert.True(card.IsEmissive);
            Assert.Equal(NifLegacyEmissiveSource.VertexColors, card.LegacyEmissiveSource);
            Assert.True(card.UseVertexColors);
            Assert.True(card.UseVertexAlphaForOpacity);
            Assert.True(card.IsDoubleSided);
            Assert.Equal(NifBillboardMode.RotateAboutUp, card.BillboardMode);
            AssertIdentityFrame(card);
            Assert.Equal(Vector3.One, Decode(card).SpecularColor);
        }

        // REFR 0x0004F418 in FortOntus (design D-10) maps the NIF's +Y to world up; mode 1 turns about the node's own
        // Y, so the ground glow (front +Y) keeps its normal on world up and lies flat on the brazier.
        var glow = Card(model, 112, "FireOpenSmall:2");
        var placement = PlacedReferenceTransform.ComposeWorldMatrix(
            483.9f, -2529.3f, -224f, -1.6152f, -1.5703f, 0.0444f, 1f);
        var camera = new Vector3(900f, -2785f, -120f);
        var world = NifBillboardFacing.ResolveNodeFrameWorld(
            glow.BillboardMode, glow.BillboardNodeFrame!.Value, placement, camera, Vector3.Zero);
        VectorAssert.Equal(Vector3.UnitZ, Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, world)), 1e-4f);

        // Control (verifier V-4): HEAD's route keeps the winding front horizontal, the card standing upright.
        var front = NifBillboardFacing.ResolveFrontNormal(GpuMeshUploader.BuildVertices(glow), glow.Triangles);
        var headCenter = Vector3.Transform(Decode(glow).LocalBoundsCenter, placement);
        var head = NifBillboardFacing.ResolveRotation(
            glow.BillboardMode, front, camera - headCenter, Vector3.Normalize(headCenter - camera));
        Assert.True(MathF.Abs(Vector3.Normalize(Vector3.TransformNormal(front, head)).Z) < 1e-3f);
    }

    // P3: vertex color [22] (0, 0), material [6] emissive (1, 1, 1) whose head controller is a NiAlphaController (so
    // no animated emissive), stencil [5], root billboard [0] u16 1.
    [Fact]
    public void FxLightBeam02_HangsFromItsAnchorUnderADownwardPlacement()
    {
        var model = ExtractWorldView(ReadNif(OblivionMeshes, @"meshes\dungeons\misc\fx\fxlightbeam02.nif",
            FxLightBeam02Sha256));
        var beam = Card(model, 4, "FXLightBeamLong01:0");
        Assert.Equal(NifLegacyEmissiveSource.MaterialEmissive, beam.LegacyEmissiveSource);
        Assert.Null(beam.AnimatedEmissiveColor);
        Assert.Equal((1f, 1f, 1f), beam.EmissiveColor);
        Assert.True(beam.IsDoubleSided);
        Assert.Equal(NifBillboardMode.RotateAboutUp, beam.BillboardMode);
        AssertIdentityFrame(beam);
        var decoded = Decode(beam);
        Assert.Equal(Vector3.One, decoded.SpecularColor);

        // RedLightBeam's five REFRs map +Y down (history-3); this placement does the same at scale 10. Mode 1 keeps the
        // node's Y on the placement's -Z, so the vertex with the largest model Y lands at -10 y (about -17, A-2).
        var placement = PlacedReferenceTransform.ComposeWorldMatrix(0f, 0f, 0f, MathF.PI / 2f, 0f, 0f, 10f);
        var camera = new Vector3(500f, 0f, -2000f);
        var vertices = GpuMeshUploader.BuildVertices(beam);
        var top = vertices.MaxBy(static vertex => vertex.Position.Y).Position;
        var world = NifBillboardFacing.ResolveNodeFrameWorld(
            beam.BillboardMode, beam.BillboardNodeFrame!.Value, placement, camera, Vector3.Zero);
        var topZ = Vector3.Transform(top, world).Z;
        Assert.InRange(topZ, -10f * top.Y - 0.1f, -10f * top.Y + 0.1f);
        Assert.True(topZ < 0f);
        // The beam's span is unchanged: the faced bounds center sits at the height of the placement's.
        var center = decoded.LocalBoundsCenter;
        var placedCenterZ = Vector3.Transform(center, placement).Z;
        Assert.InRange(Vector3.Transform(center, world).Z, placedCenterZ - 0.1f, placedCenterZ + 0.1f);

        // Control: HEAD's route anchors the bounds center thousands of units up and turns the beam end for end, so
        // the same vertex lands above +5,000 instead of just below the anchor.
        var headCenter = Vector3.Transform(center, placement);
        var front = NifBillboardFacing.ResolveFrontNormal(vertices, beam.Triangles);
        var head = Matrix4x4.CreateScale(10f) * NifBillboardFacing.ResolveRotation(
            beam.BillboardMode, front, camera - headCenter, Vector3.Normalize(headCenter - camera));
        head.Translation = headCenter - Vector3.TransformNormal(center, head);
        Assert.True(Vector3.Transform(top, head).Z > 5000f);
    }

    // P4: root billboard [0] stores u16 5 and the card is its direct child; vertex color [92] (0, 0), material [93];
    // the card's property list names no NiStencilProperty, the near miss that shows part B reads per property.
    [Fact]
    public void FireTorchSmall_CardIsModeFiveAndStaysSingleSided()
    {
        var model = ExtractWorldView(ReadNif(OblivionMeshes, @"meshes\fire\firetorchsmall.nif", FireTorchSmallSha256));
        var card = Card(model, 67, "FireTorchSmall:0");

        Assert.Equal(NifBillboardMode.BsRotateAboutUp, card.BillboardMode);
        Assert.Equal(NifLegacyEmissiveSource.MaterialEmissive, card.LegacyEmissiveSource);
        Assert.False(card.IsDoubleSided);
        AssertIdentityFrame(card);
        Assert.Equal(Vector3.One, Decode(card).SpecularColor);

        // A camera at node + (300, 300, 0) gives golden G6's rows: Z-up frame, local +Z toward the camera.
        var world = NifBillboardFacing.ResolveNodeFrameWorld(
            card.BillboardMode, card.BillboardNodeFrame!.Value, Matrix4x4.Identity, new Vector3(300f, 300f, 0f),
            Vector3.Zero);
        MatrixAssert.Equal(
            new Matrix4x4(
                -0.707107f, 0.707107f, 0f, 0f,
                0f, 0f, 1f, 0f,
                0.707107f, 0.707107f, 0f, 0f,
                0f, 0f, 0f, 1f),
            world,
            1e-5f);
    }

    // P5: every visible lighting-mode-0 card of the Fire\ meshes, by route and stencil, and nothing else emissive.
    [Fact]
    public void FireCards_EveryVisibleCardTakesItsRouteItsStencilAndAuthoredNodeFrame()
    {
        var cards = 0;
        var doubleSided = 0;
        foreach (var mesh in FireMeshes)
        {
            var model = ExtractWorldView(ReadNif(OblivionMeshes, mesh.Path, mesh.Sha256));
            Assert.Equal(
                mesh.Cards.Select(static card => card.Block).Order(),
                model.Submeshes.Where(static sub => sub.IsEmissive).Select(static sub => sub.SourceBlockIndex).Order());
            foreach (var expected in mesh.Cards)
            {
                var card = Card(model, expected.Block, expected.Name);
                Assert.Equal(expected.Source, card.LegacyEmissiveSource);
                Assert.Equal(expected.Stencil, card.IsDoubleSided);
                AssertAuthoredFrame(card, expected.OriginZ);
                cards++;
                doubleSided += card.IsDoubleSided ? 1 : 0;
            }
        }

        Assert.Equal(25, cards);
        Assert.Equal(18, doubleSided);
    }

    // P6: one legacy stencil per stream version (design d11): Flags u16 + 29 bytes at 10.0.1.x, 29 bytes above, Draw
    // Mode 3 as the last u32. The old u16 read gave 0 at 10.0.1.x and 1 elsewhere, false on all six.
    [Theory]
    [InlineData(false, @"meshes\characters\imperial\female\hair01.nif",
        "22C0EEC82F05432E415646059450CB712164166F2B57CAEA919EC02769A7CDEF", 0x0A000100u, 17, 21)]
    [InlineData(false, @"meshes\creatures\minotaur\hair02.nif",
        "AD322C164F7A60D8A14EB455127E2192A3215CFFED50566000F9CC5B16E4149B", 0x0A000102u, 2, 8)]
    [InlineData(false, @"meshes\dungeons\ayleidruins\interior\arwelkydclusterfx01.nif",
        "A5BA3023429F4BA0029AC06ED6A116A2BE85D370179A2EF8131C5DDA1F4518B8", 0x0A01006Au, 6, 12)]
    [InlineData(false, @"meshes\architecture\arena\arenafactionbannerblue01static.nif",
        "9F799B80694ECAE79356C7322AED924FA77469BB4D4559C58004D0DD39C20CB0", 0x0A020000u, 6, 7)]
    [InlineData(false, @"meshes\architecture\anvil\altarcloth01.nif",
        "810A0C7FEA210A6C3D651E689F62A2752CF8711CE5066AF68A2829C97B45B7CA", 0x14000004u, 2, 4)]
    [InlineData(true, @"meshes\architecture\city\citywalls\cityborderdoordementia.nif",
        "FDA682171E6FC5AABE3A522CF49CAF2A213B4A94C63A9CC515CB1CAF5405B864", 0x14000005u, 45, 47)]
    public void LegacyStencil_OneShapePerStreamVersionReadsDrawBoth(
        bool shiveringIsles, string meshPath, string sha256, uint version, int shapeBlock, int stencilBlock)
    {
        var (data, nif) = ReadNif(shiveringIsles ? ShiveringIslesMeshes : OblivionMeshes, meshPath, sha256);

        Assert.Equal(version, nif.BinaryVersion);
        Assert.Equal("NiStencilProperty", nif.Blocks[stencilBlock].TypeName);
        var properties = Assert.IsType<List<int>>(NifBlockParsers.ParseShapePropertyRefs(
            data, nif.Blocks[shapeBlock], nif.BsVersion, nif.BinaryVersion, nif.IsBigEndian, nif.HasInlineStrings));
        Assert.Contains(stencilBlock, properties);
        Assert.True(NifBlockParsers.ReadIsDoubleSided(data, nif, properties));
    }

    // Design review FB-R2: part B reaches every extractor, so Oblivion's body meshes turn double-sided too: their
    // second skin shape lists its own NiStencilProperty (Draw Mode 3); the first lists none and stays single-sided.
    [Theory]
    [InlineData(@"meshes\characters\_male\femaleupperbody.nif",
        "FB0F331247BFA67BF9996044B7F0C807B69FF1665E8CD5F94CFFBE0416BEDF13", 22, 27, 1)]
    [InlineData(@"meshes\characters\_male\lowerbody.nif",
        "A123CF2C1CE0D6D6547F55DE9CE2BEB506B26BDD2C95586DBDFEDC3496726D45", 16, 21, 1)]
    public void BodyMeshes_TheirStencilShapesTurnDoubleSidedThroughBothExtractors(
        string meshPath, string sha256, int stencilShape, int stencilBlock, int plainShape)
    {
        var (data, nif) = ReadNif(OblivionMeshes, meshPath, sha256);
        Assert.Equal("NiStencilProperty", nif.Blocks[stencilBlock].TypeName);

        var rendered = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(data, nif, bindPoseOnly: true));
        Assert.True(Assert.Single(rendered.Submeshes, sub => sub.SourceBlockIndex == stencilShape).IsDoubleSided);
        Assert.False(Assert.Single(rendered.Submeshes, sub => sub.SourceBlockIndex == plainShape).IsDoubleSided);

        var exported = NifExportExtractor.Extract(data, nif).MeshParts;
        var exportedStencil = exported.Where(part => part.Submesh.SourceBlockIndex == stencilShape).ToArray();
        var exportedPlain = exported.Where(part => part.Submesh.SourceBlockIndex == plainShape).ToArray();
        Assert.NotEmpty(exportedStencil);
        Assert.NotEmpty(exportedPlain);
        Assert.All(exportedStencil, static part => Assert.True(part.Submesh.IsDoubleSided));
        Assert.All(exportedPlain, static part => Assert.False(part.Submesh.IsDoubleSided));
    }

    private static (byte[] Data, NifInfo Nif) ReadNif(string? archivePath, string meshPath, string sha256)
    {
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage("The Oblivion meshes BSA"));
        using var archive = ArchiveReader.Open(archivePath);
        var data = Assert.IsType<byte[]>(archive.ReadFile(meshPath));
        Assert.SkipUnless(
            string.Equals(Convert.ToHexString(SHA256.HashData(data)), sha256, StringComparison.Ordinal),
            $"{meshPath} is not the pinned retail file; another build is installed.");
        return (data, Assert.IsType<NifInfo>(NifParser.Parse(data)));
    }

    /// <summary>The world view's extraction (ReferenceMeshDecoder12's options).</summary>
    private static NifRenderableModel ExtractWorldView((byte[] Data, NifInfo Nif) source)
    {
        return Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            source.Data,
            source.Nif,
            skipSkinning: true,
            treatRootsAsIdentity: true,
            collectBillboards: true,
            dropBoneAttachedShapes: true));
    }

    private static RenderableSubmesh Card(NifRenderableModel model, int block, string name)
    {
        var card = Assert.Single(model.Submeshes, sub => sub.SourceBlockIndex == block);
        Assert.Equal(name, card.ShapeName);
        return card;
    }

    private static void AssertIdentityFrame(RenderableSubmesh card)
    {
        AssertAuthoredFrame(card, 0f);
    }

    private static void AssertAuthoredFrame(RenderableSubmesh card, float originZ)
    {
        // Identity rotation and scale 1; retain the literal source translation instead of the rounded census.
        Assert.True(card.IsBillboard);
        Assert.True(card.BillboardNodeFrame.HasValue);
        MatrixAssert.Equal(Matrix4x4.CreateTranslation(0f, 0f, originZ), card.BillboardNodeFrame.Value, 1e-5f);
    }

    private static DecodedSubmesh12 Decode(RenderableSubmesh card)
    {
        return ReferenceSubmeshDecoder12.Decode(
            card,
            new ReferenceSubmeshDecodeOptions12(card.DiffuseTexturePath, card.NormalMapTexturePath));
    }

    private sealed record FireCard(int Block, string Name, NifLegacyEmissiveSource Source, bool Stencil, float OriginZ = 0f);

    private sealed record FireMesh(string Path, string Sha256, FireCard[] Cards);
}

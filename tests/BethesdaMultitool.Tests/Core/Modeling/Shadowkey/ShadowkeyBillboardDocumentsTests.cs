using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The one-node billboard document of a Shadowkey effect (<see cref="ShadowkeyBillboardDocuments" />) over a synthetic
///     sprite written from the literal layout (<see cref="ShadowkeySpriteTestData.Sprite" />): 16 x 4, palette entry
///     n = 0x0100 + n, row 0 the span [3, 13) holding 10 to 19, row 1 [0, 16) holding 30 to 45, row 2 empty, row 3 the
///     span [7, 8) holding 50; slot 181. The quad is 256 x 640 half extents (crypt1's third effect). Expected positions and
///     directions are written here from the declared rule (front -Y, up +Z, camera right = forward x up), and the facing
///     is evaluated by Shared's own evaluator.
/// </summary>
public sealed class ShadowkeyBillboardDocumentsTests
{
    private const int Slot = 181;
    private const int HalfWidth = 256;
    private const int HalfHeight = 640;

    /// <summary>The coordinate tolerance of a faced point (float32 matrices at coordinates up to 26,609).</summary>
    private const double Tolerance = 0.05;

    /// <summary>The quad's indices, counter-clockwise seen from -Y.</summary>
    private static readonly int[] ExpectedIndices = [0, 3, 2, 0, 2, 1];

    /// <summary>The quad's corners for half extents 256 and 640: top left, top right, bottom right, bottom left.</summary>
    private static readonly Vector3[] ExpectedPositions =
    [
        new(-256, 0, 1280), new(256, 0, 1280), new(256, 0, 0), new(-256, 0, 0)
    ];

    /// <summary>The quad's UVs: (0, 0) top left to (1, 1) bottom right.</summary>
    private static readonly Vector2[] ExpectedUvs = [new(0, 0), new(1, 0), new(1, 1), new(0, 1)];

    /// <summary>The one node, the one input image and the one layer-set member: index 0.</summary>
    private static readonly int[] FirstOnly = [0];

    /// <summary>The layer set the viewer turns off.</summary>
    private static readonly HashSet<string> HiddenEffects = new(StringComparer.Ordinal)
    {
        ShadowkeyBillboardDocuments.LayerSetId
    };

    /// <summary>Another set's identity, which the document does not declare.</summary>
    private static readonly HashSet<string> HiddenOther = new(StringComparer.Ordinal) { "shadowkey.zone.roofs" };

    /// <summary>The four blends that draw.</summary>
    private static readonly ShadowkeyBillboardBlend[] DrawnBlends =
    [
        ShadowkeyBillboardBlend.Quarter, ShadowkeyBillboardBlend.Half, ShadowkeyBillboardBlend.ThreeQuarters,
        ShadowkeyBillboardBlend.Opaque
    ];

    /// <summary>
    ///     The quad stands on its bottom center: top left (-256, 0, 1280), top right (256, 0, 1280), bottom right (256, 0,
    ///     0), bottom left (-256, 0, 0), UVs top left (0, 0) to bottom right (1, 1), indices counter-clockwise from -Y; the
    ///     declaration is an unlocked camera-plane billboard, rigid, front -Y, up +Z, the camera's roll, reverse-engineered.
    ///     Catches a quad about its center (a vertex below 0) and a declaration locked about an axis.
    /// </summary>
    [Fact]
    public void TheQuad_StandsOnItsBottomCenter()
    {
        var vertices = ShadowkeyBillboardDocuments.QuadVertices(HalfWidth, HalfHeight);

        Assert.Equal(ExpectedPositions, vertices.Select(static vertex => vertex.Position));
        Assert.Equal(ExpectedUvs, vertices.Select(static vertex => vertex.TexCoord));
        Assert.All(vertices, static vertex => Assert.True(vertex.Position.Z >= 0));
        Assert.Equal(ExpectedIndices, ShadowkeyBillboardDocuments.QuadIndices);
        var declaration = ShadowkeyBillboardDocuments.Declaration;
        Assert.Equal(SceneBillboardAim.CameraPlane, declaration.Aim);
        Assert.Null(declaration.LockedAxis);
        Assert.Null(declaration.LockedAxisFrame);
        Assert.True(declaration.Rigid);
        Assert.Equal(-Vector3.UnitY, declaration.Front);
        Assert.Equal(Vector3.UnitZ, declaration.Up);
        Assert.Equal(SceneBillboardRoll.Camera, declaration.Roll);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, declaration.FacingProvenance);
    }

    /// <summary>
    ///     The sampler is nearest, clamped both ways, and the document's material samples through it. Catches a Linear
    ///     sampler, which passes every decode test and bleeds the left-out texel into its neighbor when magnified.
    /// </summary>
    [Fact]
    public void TheSampler_IsNearestAndClamped()
    {
        var document = Build(ShadowkeyBillboardBlend.Half, true);

        var expected = new SceneSampler(SceneTextureWrap.ClampToEdge, SceneTextureWrap.ClampToEdge,
            SceneTextureFilter.Nearest, SceneTextureFilter.Nearest);
        Assert.Equal(expected, ShadowkeyBillboardDocuments.Sampler);
        var material = Assert.Single(document.Materials);
        var texture = material.Texture.GetValueOrDefault();
        Assert.True(material.Texture.HasValue);
        Assert.Equal(expected, document.Samplers[texture.SamplerIndex]);
        Assert.Equal(1, texture.ImageIndex);
    }

    /// <summary>
    ///     A level camera looking along +Y with +Z up sees the picture unmirrored: the faced top-left vertex is the anchor
    ///     plus (-256, 0, 1280), on the screen's left. Control: the same declaration with front +Y puts that vertex at
    ///     +256 (mirrored). Catches front +Y.
    /// </summary>
    [Fact]
    public void ALevelCamera_SeesItUnmirrored()
    {
        var anchor = new Vector3(1000, 2000, -300);
        var camera = new CameraPose(anchor - new Vector3(0, 5000, 0), Vector3.UnitY, Vector3.UnitZ);
        var mirrored = new SceneBillboard(SceneBillboardAim.CameraPlane, null, true, Vector3.Zero, Vector3.Zero, null,
            Vector3.UnitY, Vector3.UnitZ, SceneBillboardRoll.Camera, lockedAxisFrame: null);

        var topLeft = Faced(ShadowkeyBillboardDocuments.Declaration, anchor, camera, new Vector3(-256, 0, 1280));
        var control = Faced(mirrored, anchor, camera, new Vector3(-256, 0, 1280));

        AssertNear(anchor + new Vector3(-256, 0, 1280), topLeft);
        Assert.Equal(anchor.X + 256, control.X, Tolerance);
    }

    /// <summary>
    ///     A camera pitched 30 degrees down (forward (0, cos 30, -sin 30)) keeps the picture upright on the screen: the top
    ///     center is the anchor plus 1280 x camera up, and every vertex lies at the anchor's depth along camera forward.
    ///     Control: the card precedents' shape turned to +Z (camera-plane, locked about document +Z) puts the top center at
    ///     the anchor plus (0, 0, 1280). Catches a lock about +Z.
    /// </summary>
    [Fact]
    public void APitchedCamera_KeepsItUprightOnTheScreen()
    {
        var anchor = new Vector3(26609, 19456, -1152);
        var pitch = Math.PI / 6;
        var forward = new Vector3(0, (float)Math.Cos(pitch), -(float)Math.Sin(pitch));
        var camera = new CameraPose(anchor - forward * 6000, forward, Vector3.UnitZ);
        var locked = new SceneBillboard(SceneBillboardAim.CameraPlane, Vector3.UnitZ, true, Vector3.Zero, Vector3.Zero,
            null, -Vector3.UnitY, Vector3.UnitZ, null, SceneBillboardAxisFrame.Document);

        var top = Faced(ShadowkeyBillboardDocuments.Declaration, anchor, camera, new Vector3(0, 0, 1280));
        var lockedTop = Faced(locked, anchor, camera, new Vector3(0, 0, 1280));

        AssertNear(anchor + camera.Up * 1280, top);
        foreach (var vertex in ShadowkeyBillboardDocuments.QuadVertices(HalfWidth, HalfHeight))
        {
            var faced = Faced(ShadowkeyBillboardDocuments.Declaration, anchor, camera, vertex.Position);
            Assert.Equal(0, Vector3.Dot(faced - anchor, camera.Forward), Tolerance);
        }

        AssertNear(anchor + new Vector3(0, 0, 1280), lockedTop);
        Assert.True(Vector3.Distance(top, lockedTop) > 100);
    }

    /// <summary>
    ///     Under four camera poses the bottom edge's midpoint stays at the translation. Catches a pivot at the quad's center
    ///     or an anchor offset, which would move it.
    /// </summary>
    [Fact]
    public void TheBottomCenter_NeverMoves()
    {
        var anchor = new Vector3(384, 640, 64);
        Vector3[] forwards = [Vector3.UnitY, -Vector3.UnitX, new Vector3(0.6f, 0.6f, -0.5f), new Vector3(-0.3f, 0.2f, 0.9f)];
        foreach (var forward in forwards)
        {
            var camera = new CameraPose(anchor - Vector3.Normalize(forward) * 3000, forward, Vector3.UnitZ);
            AssertNear(anchor, Faced(ShadowkeyBillboardDocuments.Declaration, anchor, camera, Vector3.Zero));
        }
    }

    /// <summary>
    ///     The material follows the blend: Half is Blend with base alpha 0.5, Quarter 0.25, ThreeQuarters 0.75; Opaque is
    ///     Mask at 0.5 for a picture with a hole and Opaque for a full one; every one unlit and double-sided; NotDrawn is
    ///     refused. Catches Blend for an opaque effect and a wrong share.
    /// </summary>
    [Fact]
    public void TheMaterial_FollowsTheBlend()
    {
        var half = ShadowkeyBillboardDocuments.Material(Slot, 1, ShadowkeyBillboardBlend.Half, true);
        var quarter = ShadowkeyBillboardDocuments.Material(Slot, 1, ShadowkeyBillboardBlend.Quarter, true);
        var threeQuarters = ShadowkeyBillboardDocuments.Material(Slot, 1, ShadowkeyBillboardBlend.ThreeQuarters, true);
        var masked = ShadowkeyBillboardDocuments.Material(Slot, 1, ShadowkeyBillboardBlend.Opaque, true);
        var opaque = ShadowkeyBillboardDocuments.Material(Slot, 1, ShadowkeyBillboardBlend.Opaque, false);

        Assert.Equal((SceneAlphaMode.Blend, new Vector4(1, 1, 1, 0.5f)), (half.AlphaMode, half.BaseColor));
        Assert.Equal((SceneAlphaMode.Blend, 0.25f), (quarter.AlphaMode, quarter.BaseColor.W));
        Assert.Equal((SceneAlphaMode.Blend, 0.75f), (threeQuarters.AlphaMode, threeQuarters.BaseColor.W));
        Assert.Equal((SceneAlphaMode.Mask, 0.5f, Vector4.One), (masked.AlphaMode, masked.AlphaCutoff, masked.BaseColor));
        Assert.Equal((SceneAlphaMode.Opaque, Vector4.One), (opaque.AlphaMode, opaque.BaseColor));
        SceneMaterial[] all = [half, quarter, threeQuarters, masked, opaque];
        Assert.All(all, static material => Assert.Equal((true, true), (material.Unlit, material.DoubleSided)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ShadowkeyBillboardDocuments.Material(Slot, 1, ShadowkeyBillboardBlend.NotDrawn, true));
    }

    /// <summary>
    ///     For each blend that draws, the document holds exactly one material and it equals Material(slot, 1, blend, hole)
    ///     field by field (the picture has transparent pixels). Catches a second place that states the mix.
    /// </summary>
    [Fact]
    public void TheDocument_TakesItsMaterialFromTheOnePlace()
    {
        foreach (var blend in DrawnBlends)
        {
            var document = Build(blend, true);
            var actual = Assert.Single(document.Materials);
            var expected = ShadowkeyBillboardDocuments.Material(Slot, 1, blend, true);

            Assert.Equal((expected.Name, expected.BaseColor, expected.Texture, expected.AlphaMode, expected.AlphaCutoff),
                (actual.Name, actual.BaseColor, actual.Texture, actual.AlphaMode, actual.AlphaCutoff));
            Assert.Equal((expected.DoubleSided, expected.Unlit), (actual.DoubleSided, actual.Unlit));
            Assert.Equal(0, document.Meshes[0].Primitives[0].MaterialIndex);
        }
    }

    /// <summary>
    ///     The name rule: MaterialName(181, Half) is "shadowkey.effect/global.spr#181/blend/2"; IsEffectMaterial is true for
    ///     the material of every drawn blend; NotDrawn is refused. Control: false for a material named "global.spr#181
    ///     billboard" and for one named "Shadowkey.Effect/global.spr#181/blend/2" (ordinal). Catches an effect material no
    ///     code can tell from another, and a name without the blend (two documents of one slot sharing a name).
    /// </summary>
    [Fact]
    public void EffectMaterials_AreNamedByTheRule()
    {
        Assert.Equal("shadowkey.effect/global.spr#181/blend/2",
            ShadowkeyBillboardDocuments.MaterialName(Slot, ShadowkeyBillboardBlend.Half));
        Assert.Equal(DrawnBlends.Length,
            DrawnBlends.Select(static blend => ShadowkeyBillboardDocuments.MaterialName(Slot, blend)).Distinct().Count());
        Assert.All(DrawnBlends, static blend => Assert.True(ShadowkeyBillboardDocuments.IsEffectMaterial(
            ShadowkeyBillboardDocuments.Material(Slot, 1, blend, true))));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ShadowkeyBillboardDocuments.MaterialName(Slot, ShadowkeyBillboardBlend.NotDrawn));
        Assert.False(ShadowkeyBillboardDocuments.IsEffectMaterial(new SceneMaterial("global.spr#181 billboard",
            Vector4.One)));
        Assert.False(ShadowkeyBillboardDocuments.IsEffectMaterial(new SceneMaterial(
            "Shadowkey.Effect/global.spr#181/blend/2", Vector4.One)));
    }

    /// <summary>
    ///     The texts say the mix is on display-encoded colors without the game's 4-bit floor, with our arithmetic (127 or
    ///     128 against 119); MixDrawn(Half) holds those words, MixDrawn(Quarter) 25%, MixDrawn(Opaque) nothing;
    ///     EffectApproximations quotes MixApproximation. Catches a text that calls the blend the game's, or that still says
    ///     linear light.
    /// </summary>
    [Fact]
    public void TheMixTexts_StateTheEncodedMixWithoutTheFloor()
    {
        const string mix = ShadowkeyBillboardDocuments.MixApproximation;
        Assert.Contains("display-encoded", mix, StringComparison.Ordinal);
        Assert.Contains("without the game's 4-bit floor", mix, StringComparison.Ordinal);
        Assert.Contains("each channel floored", mix, StringComparison.Ordinal);
        Assert.Contains("127 or 128", mix, StringComparison.Ordinal);
        Assert.Contains("7 x 17 = 119", mix, StringComparison.Ordinal);
        Assert.Contains("never darker", mix, StringComparison.Ordinal);
        Assert.DoesNotContain("linear light", mix, StringComparison.Ordinal);
        Assert.DoesNotContain("188", mix, StringComparison.Ordinal);
        Assert.Equal("drawn here as a 50% mix of the display-encoded colors, without the game's 4-bit floor",
            ShadowkeyBillboardDocuments.MixDrawn(ShadowkeyBillboardBlend.Half));
        Assert.Contains("25%", ShadowkeyBillboardDocuments.MixDrawn(ShadowkeyBillboardBlend.Quarter),
            StringComparison.Ordinal);
        Assert.Contains("75%", ShadowkeyBillboardDocuments.MixDrawn(ShadowkeyBillboardBlend.ThreeQuarters),
            StringComparison.Ordinal);
        Assert.Empty(ShadowkeyBillboardDocuments.MixDrawn(ShadowkeyBillboardBlend.Opaque));
        Assert.Empty(ShadowkeyBillboardDocuments.MixDrawn(ShadowkeyBillboardBlend.NotDrawn));
        Assert.Contains(ShadowkeyBillboardDocuments.MixApproximation, ShadowkeyBillboardDocuments.EffectApproximations,
            StringComparison.Ordinal);
        Assert.DoesNotContain("as the game", ShadowkeyBillboardDocuments.EffectApproximations, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Image 0 is the source reference with the blob as its original and its location in the pack; its PNG decodes to
    ///     the 2D form. Image 1 is derived from image 0 by the billboard recipe and its PNG decodes to the 3D form. Control:
    ///     the two decoded pictures differ (the 2D form keeps the first pixels). Catches the 2D picture bound to the
    ///     material. Decoded by the tests' own PNG reader (<see cref="ShadowkeyModelTestSupport.DecodePng" />).
    /// </summary>
    [Fact]
    public void TheImages()
    {
        var blob = Blob();
        var sprite = ShadowkeySpritePack.ParseSprite(blob, Slot, "global.spr[181]");
        var pack = new AssetReference("memory", "global.spr");
        var document = ShadowkeyBillboardDocuments.Build(sprite, pack, 1234, blob, HalfWidth, HalfHeight,
            ShadowkeyBillboardBlend.Half, true, TestContext.Current.CancellationToken);

        Assert.Equal(2, document.Images.Count);
        var source = document.Images[0].Source;
        Assert.NotNull(source);
        Assert.Equal(SceneImageOrigin.SourceReference, source.Origin);
        Assert.NotNull(source.Original);
        Assert.Equal(blob, source.Original.CopyContent());
        Assert.NotNull(source.Location);
        Assert.Equal(1234L, source.Location.ByteOffset);
        Assert.Equal(blob.Length, source.Location.ByteLength);
        var derived = document.Images[1].Source;
        Assert.NotNull(derived);
        Assert.Equal(SceneImageOrigin.Derived, derived.Origin);
        Assert.NotNull(derived.Derivation);
        Assert.Equal(ShadowkeyBillboardDocuments.BillboardRecipe, derived.Derivation.Recipe);
        Assert.Equal(FirstOnly, derived.Derivation.InputImageIndices);
        Assert.NotNull(derived.Derivation.Payload);

        var flat = Visible(ShadowkeyModelTestSupport.DecodePng(source.StandardPayload!.Payload.Content).Rgba());
        var billboard = Visible(ShadowkeyModelTestSupport.DecodePng(derived.Derivation.Payload.Content).Rgba());
        Assert.Equal(Visible(sprite.ToBlitRgba()), flat);
        Assert.Equal(Visible(sprite.ToBillboardRgba()), billboard);
        Assert.NotEqual(flat, billboard);
        Assert.Equal("row-major", derived.Derivation.Descriptor!.Layout);
        Assert.Equal("row-major", source.StandardPayload!.Descriptor.Layout);
    }

    /// <summary>
    ///     The layer set is declared once with the label "Effects at load", on by default, member node 0, and only with
    ///     declareLayerSet; the world view's lowering with the set turned off leaves node 0 without its mesh. Control: turning
    ///     off another set leaves the mesh. Catches a set that hides nothing.
    /// </summary>
    [Fact]
    public void TheLayerSet()
    {
        var token = TestContext.Current.CancellationToken;
        var document = Build(ShadowkeyBillboardBlend.Half, true);

        var set = Assert.Single(document.LayerSets);
        Assert.Equal((ShadowkeyBillboardDocuments.LayerSetId, "Effects at load", true),
            (set.Id, set.Label, set.DefaultOn));
        Assert.Equal(FirstOnly, set.Members);
        Assert.Empty(Build(ShadowkeyBillboardBlend.Half, false).LayerSets);
        Assert.Null(WorldSceneLayerLowering.Lower(document, "k", HiddenEffects, token).Document.Nodes[0].MeshIndex);
        Assert.Equal(0, WorldSceneLayerLowering.Lower(document, "k", HiddenOther, token).Document.Nodes[0].MeshIndex);
    }

    /// <summary>Half extents of 0 or less are refused; 1 is admitted. Catches a quad of no size placed.</summary>
    [Fact]
    public void NonpositiveSizes_AreRefused()
    {
        var blob = Blob();
        var sprite = ShadowkeySpritePack.ParseSprite(blob, Slot, "global.spr[181]");
        var token = TestContext.Current.CancellationToken;

        Assert.Throws<ArgumentOutOfRangeException>(() => ShadowkeyBillboardDocuments.Build(sprite, null, 0, blob, 0,
            HalfHeight, ShadowkeyBillboardBlend.Half, true, token));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShadowkeyBillboardDocuments.Build(sprite, null, 0, blob,
            HalfWidth, -1, ShadowkeyBillboardBlend.Half, true, token));
        Assert.Single(ShadowkeyBillboardDocuments.Build(sprite, null, 0, blob, 1, 1, ShadowkeyBillboardBlend.Half,
            true, token).Nodes);
    }

    /// <summary>The synthetic blob (see the type remarks).</summary>
    private static byte[] Blob()
    {
        var palette = Enumerable.Range(0, 64).Select(static n => (ushort)(0x0100 + n)).ToArray();
        (int X0, int X1, byte[] Indices)[] rows =
        [
            (3, 13, Enumerable.Range(10, 10).Select(static n => (byte)n).ToArray()),
            (0, 16, Enumerable.Range(30, 16).Select(static n => (byte)n).ToArray()),
            (ShadowkeySpriteTestData.EmptyRowMarker, ShadowkeySpriteTestData.EmptyRowMarker, Array.Empty<byte>()),
            (7, 8, Enumerable.Repeat((byte)50, 1).ToArray())
        ];
        return ShadowkeySpriteTestData.Sprite(16, 4, palette, rows);
    }

    private static ModelDocument Build(ShadowkeyBillboardBlend blend, bool declareLayerSet)
    {
        var blob = Blob();
        var sprite = ShadowkeySpritePack.ParseSprite(blob, Slot, "global.spr[181]");
        return ShadowkeyBillboardDocuments.Build(sprite, null, 0, blob, HalfWidth, HalfHeight, blend, declareLayerSet,
            TestContext.Current.CancellationToken);
    }

    /// <summary>A node-local point placed at <paramref name="anchor" /> and faced by Shared's evaluator.</summary>
    private static Vector3 Faced(SceneBillboard declaration, Vector3 anchor, CameraPose camera, Vector3 local)
    {
        var faced = SceneBillboardEvaluator.Evaluate(declaration, Matrix4x4.CreateTranslation(anchor), camera);
        return Vector3.Transform(local, faced);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, Tolerance);
        Assert.Equal(expected.Y, actual.Y, Tolerance);
        Assert.Equal(expected.Z, actual.Z, Tolerance);
    }

    /// <summary>RGBA with the color of every transparent pixel cleared, so two encodings of transparency compare equal.</summary>
    private static byte[] Visible(byte[] rgba)
    {
        var copy = (byte[])rgba.Clone();
        for (var at = 0; at < copy.Length; at += 4)
        {
            if (copy[at + 3] == 0)
            {
                copy[at] = 0;
                copy[at + 1] = 0;
                copy[at + 2] = 0;
            }
        }

        return copy;
    }
}

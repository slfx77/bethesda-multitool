using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The NIF tagger on synthetic files read through the census (plan sections 5.1 and 5.4), the fixtures laid out by
///     <see cref="NifMaterialFixtures" /> from nif.xml: an alpha property's flag word decoded into the probe's
///     <c>blend=</c>, <c>alphatest=</c>, <c>blend+test=1</c> and <c>nosorter=1</c>; an additive blend linking the
///     geometry (<c>additive+lit=1</c>); a material's <c>emitmult!=1</c>, <c>emissive=1</c> and <c>alpha!=1</c>; and the
///     undecidable rule: a geometry whose 65 property references are summarized as count plus digest marks exactly the
///     three additive families, while 64 inline references mark nothing.
/// </summary>
/// <remarks>Controls: one flipped flag bit, and the material's default values, change exactly the named tags.</remarks>
public sealed class NifCensusTagsTests
{
    private const string ModelPath = "meshes/test/model.nif";

    [Fact]
    public async Task AnAlphaFlagWord_DecodesToTheProbesTags_AndOneBitAddsExactlyNoSorter()
    {
        var plain = await TagsAsync(Alpha(0x12ED, 128));
        var sorted = await TagsAsync(Alpha(0x32ED, 128));

        Assert.Contains("blend=SRC_ALPHA/INV_SRC_ALPHA", plain);
        Assert.Contains("alphatest=GREATER/128", plain);
        Assert.Contains("blend+test=1", plain);
        Assert.DoesNotContain("nosorter=1", plain);
        Assert.DoesNotContain(plain, static tag => tag.StartsWith("additive", StringComparison.Ordinal));
        Assert.Equal(["nosorter=1"], sorted.Except(plain).ToArray());
        Assert.Empty(plain.Except(sorted));
    }

    [Fact]
    public async Task AnAdditiveBlend_OnAnUnshadedGeometry_IsLit()
    {
        // Flags: blend on (bit 0), source SRC_ALPHA (6 << 1), destination ONE (0 << 5).
        var tags = await TagsAsync(Alpha(0x000D, 0));

        Assert.Contains("blend=SRC_ALPHA/ONE", tags);
        Assert.Contains("additive+lit=1", tags);
        Assert.DoesNotContain("additive+nonuniformvcolor=1", tags);
        Assert.DoesNotContain("additive+psys=1", tags);
    }

    [Fact]
    public async Task AMaterial_CarriesItsAuthoredValues_AndTheDefaultsDropThem()
    {
        var authored = await TagsAsync(Material(2.5f, 0.75f));
        var defaults = await TagsAsync(Material(1f, 1f));

        Assert.Contains("emitmult!=1", authored);
        Assert.Contains("alpha!=1", authored);
        Assert.Contains("emissive=1", authored);
        Assert.Equal(["alpha!=1", "emitmult!=1"], authored.Except(defaults).Order(StringComparer.Ordinal).ToArray());
        Assert.Empty(defaults.Except(authored));
    }

    [Fact]
    public async Task SixtyFiveProperties_MarkTheAdditiveFamilies_AndSixtyFourMarkNothing()
    {
        var inline = await MeshCensusOracleRuns.CensusAsync(Properties(64), ModelPath);
        var summarized = await MeshCensusOracleRuns.CensusAsync(Properties(65), ModelPath);

        Assert.Equal(MeshCensusVerdict.Supported, inline.Verdict);
        Assert.Equal(MeshCensusVerdict.Supported, summarized.Verdict);
        Assert.Empty(inline.Undecidable);
        Assert.Equal(["additive+lit", "additive+nonuniformvcolor", "additive+psys"], summarized.Undecidable);
        Assert.Equal(inline.Tags, summarized.Tags);
    }

    /// <summary>
    ///     A camera row carries the cut-2 probe's camera tags (a 4:3 symmetric perspective frustum in the exporter basis),
    ///     and a LOD Adjust of 2 adds exactly <c>camera:lodadjust!=1</c>, an orthographic flag swaps exactly the projection.
    /// </summary>
    [Fact]
    public async Task ACamera_CarriesTheProbesCameraTags_AndOneFieldChangesExactlyItsTag()
    {
        var plain = await TagsAsync(Camera(1f, false));
        var lod = await TagsAsync(Camera(2f, false));
        var orthographic = await TagsAsync(Camera(1f, true));

        Assert.Equal(["camera:aspect=1.3333", "camera:basis=exporter", "camera=perspective"],
            plain.Where(static tag => tag.StartsWith("camera", StringComparison.Ordinal)).ToArray());
        Assert.Equal(["camera:lodadjust!=1"], lod.Except(plain).ToArray());
        Assert.Empty(plain.Except(lod));
        Assert.Equal(["camera=orthographic"], orthographic.Except(plain).ToArray());
        Assert.Equal(["camera=perspective"], plain.Except(orthographic).ToArray());
    }

    /// <summary>
    ///     A <c>.kf</c> read with its skeleton (one NiControllerSequence over one NiTransformInterpolator whose
    ///     NiTransformData keys translation LINEAR; the static transform valid) carries the probe's animation vocabulary
    ///     and the static sequence tags, exactly; the sequence's cycle type changes exactly the two cycle tags.
    /// </summary>
    [Fact]
    public async Task AKfStream_CarriesTheAnimationVocabulary_AndItsCycleChangesExactlyTheCycleTags()
    {
        var clamp = await KfTagsAsync(2);
        var loop = await KfTagsAsync(0);

        Assert.Equal(
        [
            "anim:animated", "anim:key:NiTransformData/translation/LINEAR_KEY",
            "anim:seq:cb=NiTransformController|NiTransformInterpolator|ctrlRef=n", "anim:seq:cycle=CLAMP",
            "anim:state:NiTransformInterpolator/rotation/constant", "anim:state:NiTransformInterpolator/scale/constant",
            "anim:state:NiTransformInterpolator/translation/keyed+fallback", "cycle=CLAMP",
            "interp=NiTransformInterpolator"
        ], clamp);
        Assert.Equal(["anim:seq:cycle=LOOP", "cycle=LOOP"], loop.Except(clamp).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(["anim:seq:cycle=CLAMP", "cycle=CLAMP"],
            clamp.Except(loop).Order(StringComparer.Ordinal).ToArray());
    }

    /// <summary>The census tags of a fixture, which must read Supported.</summary>
    private static async Task<IReadOnlyList<string>> TagsAsync(byte[] bytes)
    {
        var record = await MeshCensusOracleRuns.CensusAsync(bytes, ModelPath);
        Assert.True(record.Verdict == MeshCensusVerdict.Supported, $"{record.Verdict}: {record.Reason}");
        return record.Tags;
    }

    /// <summary>The census tags of <see cref="Kf" /> read against the fixture skeleton through <c>bmt.skeleton</c>.</summary>
    private static async Task<IReadOnlyList<string>> KfTagsAsync(uint cycle)
    {
        const string skeleton = "skeletons/skeleton.nif";
        var record = await MeshCensusOracleRuns.CensusAsync(Kf(cycle), "meshes/test/idle.kf", null,
            NifModelKfFixtures.OneFile(skeleton, NifModelKfFixtures.Skeleton(false)), skeleton);
        Assert.True(record.Verdict == MeshCensusVerdict.Supported, $"{record.Verdict}: {record.Reason}");
        return record.Tags;
    }

    /// <summary>
    ///     0 NiControllerSequence 'Idle' (the given Cycle Type) with one NiTransformController block on 'Bip01 Pelvis', 1
    ///     NiTransformInterpolator, 2 NiTransformData (no rotation keys, LINEAR translation keys at 0 and 1, no scale
    ///     keys), laid out by <see cref="NifModelAnimationReaderTestSupport" />.
    /// </summary>
    private static byte[] Kf(uint cycle)
    {
        var builder = new NifTestFileBuilder(false, 34);
        var idle = builder.AddString("Idle");
        var type = builder.AddString(NifModelAnimationReaderTestSupport.TransformController);
        var node = builder.AddString(NifModelKfFixtures.PelvisName);
        NifModelAnimationReaderTestSupport.Add(builder, 0, "NiControllerSequence",
            NifModelAnimationReaderTestSupport.Sequence(idle,
                [NifModelAnimationReaderTestSupport.Controlled(1, node, type)], cycle: cycle));
        NifModelAnimationReaderTestSupport.Add(builder, 1, "NiTransformInterpolator",
            NifModelAnimationReaderTestSupport.TransformInterpolator(2));
        NifModelAnimationReaderTestSupport.Add(builder, 2, "NiTransformData",
            NifModelAnimationReaderTestSupport.TransformData(NifModelAnimationReaderTestSupport.NoRotation,
                (0f, 0f, 0f, 0f), (1f, 1f, 2f, 3f)));
        return builder.Build();
    }

    /// <summary>The quad with one NiAlphaProperty on the shape.</summary>
    private static byte[] Alpha(ushort flags, byte threshold)
    {
        return NifMaterialFixtures.Shape(34, [NifMaterialFixtures.FirstExtraBlock],
            builder => NifMaterialFixtures.AddAlpha(builder, flags, threshold));
    }

    /// <summary>The quad with one NiMaterialProperty on the shape.</summary>
    private static byte[] Material(float emissiveMultiplier, float alpha)
    {
        return NifMaterialFixtures.Shape(34, [NifMaterialFixtures.FirstExtraBlock],
            builder => NifMaterialFixtures.AddMaterial(builder, emissiveMultiplier, alpha));
    }

    /// <summary>
    ///     0 NiNode "Root" [1, 3], 1 NiTriShape "Shape", 2 NiTriShapeData, 3 NiCamera (nif.xml 10490: NiAVObject in the
    ///     exporter's basis, then Camera Flags, the six frustum floats, Use Orthographic Projection, the four viewport
    ///     floats, LOD Adjust, Scene and the two screen counts), its frustum (-0.4, 0.4, 0.3, -0.3).
    /// </summary>
    private static byte[] Camera(float lodAdjust, bool orthographic)
    {
        var builder = new NifTestFileBuilder(false, 34);
        NifModelTestSupport.AddNode(builder, builder.AddString("Root"), [1, 3]);
        NifModelTestSupport.AddTriShape(builder, builder.AddString("Shape"), 2);
        NifModelTestSupport.AddTriShapeData(builder, NifMaterialFixtures.Quad(), [0, 1, 2, 1, 3, 2]);
        var name = builder.AddString("Camera");
        builder.AddBlock("NiCamera", w =>
        {
            NifTestBlockLayouts.ObjectNet(w, name);
            NifTestBlockLayouts.AvObject(w, 34, 0x0E, (0f, 0f, 0f), [0f, 0f, 1f, 0f, 1f, 0f, -1f, 0f, 0f], 1f);
            w.U16(0);
            w.F32s(-0.4f, 0.4f, 0.3f, -0.3f, 1f, 5000f);
            w.Bool(orthographic);
            w.F32s(0f, 1f, 1f, 0f);
            w.F32(lodAdjust);
            w.Ref(-1);
            w.U32(0);
            w.U32(0);
        });
        return builder.Build();
    }

    /// <summary>The quad whose shape lists <paramref name="count" /> property references, each none (-1).</summary>
    private static byte[] Properties(int count)
    {
        return NifMaterialFixtures.Shape(34, [.. Enumerable.Repeat(-1, count)], static _ => { });
    }
}

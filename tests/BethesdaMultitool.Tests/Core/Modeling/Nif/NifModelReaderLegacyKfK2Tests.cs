using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifKf2004K2Fixtures;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 slice K2: the eight block types the 686 Oblivion 20.0.0.4 <c>.kf</c> use beyond the first eight
///     (<see cref="NifModelProbe.LegacyKfBlockTypes" />) are admitted, sized by the legacy measure walk exactly as written,
///     decoded through the same views as at 20.2.0.7 (the one decode path, owner ruling D5), and classified in a read
///     exactly as the 20.2.0.7 path classifies the same bodies. One synthetic file per scenario of
///     <see cref="NifKf2004K2Fixtures" />, written field by field from nif.xml, with its 20.2.0.7 twin.
/// </summary>
/// <remarks>
///     Controls, each able to fail alone: a seventeenth block type, walkable (NiColorData) or not (a type nif.xml does not
///     define), is still declined by name; a NiFloatData group stored QUADRATIC but read as LINEAR fails the key pins,
///     and the measure walk over the same rewrite no longer tiles; a NiBoolData group stored CONST but read as LINEAR
///     keeps the stride, the consumed length, every time and every value, so only the key-type pin rejects it (a tiling
///     check cannot); a skeleton without the K2 target turns the target-bound reasons into the target reason while the
///     reason decided before binding stays; and the first eight types alone hold no K2 type, so the admission is K2's.
/// </remarks>
public sealed class NifModelReaderLegacyKfK2Tests
{
    private const string KfPath = "meshes/characters/_male/idleanims/idlek2.kf";
    private const string ExplicitSkeleton = "skel/legacy.nif";

    /// <summary>
    ///     A keyed spline's unused static NaN retains its exact payload, as measured in bear/stagger.kf block 16.
    ///     Replacing it with a canonical NaN changes the pin even though both values test as NaN.
    /// </summary>
    [Fact]
    public void KeyedSpline_StaticNanPayloadIsRetainedWithoutNormalization()
    {
        const uint sourceNan = 0x7FFFE531;
        const uint canonicalNan = 0x7FC00000;
        var bytes = Build(BsplineFloatEmitter);
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        var offset = info.Blocks[K2InterpolatorBlock].DataOffset + 16;
        Assert.True(BitConverter.TryWriteBytes(bytes.AsSpan(offset), sourceNan));
        var source = new NifModelAnimationSource(NifModelAnimationReaderTestSupport.ReadState(bytes));
        Assert.True(source.TryReadBsplineFloat(K2InterpolatorBlock, out var curve));
        Assert.Equal(sourceNan, Assert.Single(curve.StaticValueBits));
        Assert.Equal(0u, Assert.Single(curve.Handles));
        Assert.True(float.IsNaN(BitConverter.UInt32BitsToSingle(sourceNan)));
        Assert.True(float.IsNaN(BitConverter.UInt32BitsToSingle(canonicalNan)));
        Assert.NotEqual(canonicalNan, Assert.Single(curve.StaticValueBits));
        var result = NifModelTestSupport.ReadWith(bytes,
            NifModelKfFixtures.OneFile(ExplicitSkeleton, NifKf2004Fixtures.BuildSkeleton()), path: KfPath,
            options: SkeletonOptions());
        var coverage = result.Coverage.GetClassification(NifModelCoverage.Identity(K2InterpolatorBlock));
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, coverage.Kind);
        Assert.Equal(NifModelAnimationReasons.NotTransformBlock, coverage.Reason);
    }

    /// <summary>The first eight .kf types, transcribed from TestOutput/cut2-prep-20260928/kf2004 (the five FNV files).</summary>
    private static readonly string[] FirstEight =
    [
        "NiControllerSequence", "NiTextKeyExtraData", "NiStringPalette", "NiTransformInterpolator", "NiTransformData",
        "NiBSplineCompTransformInterpolator", "NiBSplineData", "NiBSplineBasisData"
    ];

    /// <summary>
    ///     The 16-type bound is the measured one: the first eight, then the eight the 686 Oblivion .kf outside them use
    ///     in the order of the files using them (682, 527, 207, 89, 17, 3, 3, 1), transcribed from
    ///     TestOutput/cut2-nif-k2-20261003/receipts/k2_measure.json. Control: the list one type short differs.
    /// </summary>
    [Fact]
    public void LegacyKfBound_IsTheMeasuredSixteen()
    {
        string[] measured =
        [
            .. FirstEight, "NiFloatInterpolator", "NiFloatData", "NiBSplineCompFloatInterpolator", "NiBoolInterpolator",
            "NiBoolData", "NiPoint3Interpolator", "NiPosData", "NiBSplineTransformInterpolator"
        ];

        Assert.Equal(measured, NifModelProbe.LegacyKfBlockTypes);
        Assert.Equal(16, measured.Distinct(StringComparer.Ordinal).Count());
        Assert.NotEqual(measured[..^1], NifModelProbe.LegacyKfBlockTypes);
    }

    /// <summary>
    ///     Each scenario's file is admitted by the probe as a .kf animation stream (Supported, Confirmed, the .kf evidence).
    ///     Control: the scenario's K2 types are outside the first eight and inside the bound, so the admission is K2's.
    /// </summary>
    [Theory]
    [InlineData(FloatMorph)]
    [InlineData(BoolVisibility)]
    [InlineData(Point3Color)]
    [InlineData(BsplineFloatEmitter)]
    [InlineData(BsplineTransform)]
    public void K2Kf_IsAdmitted_AsAnAnimationStream(string scenario)
    {
        var result = NifModelTestSupport.Probe(Build(scenario));

        Assert.Equal(ModelProbeKind.Supported, result.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, result.Confidence);
        Assert.Null(result.Reason);
        Assert.Equal("NIF 20.0.0.4, user 11, BS 11, little-endian" + NifModelProbe.AnimationStreamSuffix,
            result.Evidence!.Description);
        var interpolator = K2BlockTypes(scenario)[0];
        Assert.DoesNotContain(interpolator, FirstEight);
        Assert.Contains(interpolator, NifModelProbe.LegacyKfBlockTypes);
    }

    /// <summary>
    ///     Control (i): a seventeenth block type is declined by name, whether nif.xml lays it out (NiColorData: one empty key
    ///     group, the shape of NiFloatData) or does not define it (the legacy measure walk cannot size it), by the probe and
    ///     by the read, before any block is decoded. The same file without the block reads.
    /// </summary>
    [Theory]
    [InlineData("NiColorData")]
    [InlineData("NiK2Unmeasured")]
    public void UnmeasuredSeventeenthType_IsStillDeclinedByName(string blockType)
    {
        var bytes = NifKf2004Fixtures.Build(controllerType: NifKf2004Fixtures.TransformControllerType,
            extraBlockType: blockType);
        var options = SkeletonOptions();
        var resolver = NifModelKfFixtures.OneFile(ExplicitSkeleton, NifKf2004Fixtures.BuildSkeleton());

        var probe = NifModelTestSupport.Probe(bytes);
        var refusal = Assert.Throws<NotSupportedException>(() =>
            NifModelTestSupport.ReadWith(bytes, resolver, path: KfPath, options: options));

        Assert.DoesNotContain(blockType, NifModelProbe.LegacyKfBlockTypes);
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.StartsWith(NifModelProbe.LaterCutTwoCategory, probe.Reason, StringComparison.Ordinal);
        Assert.Contains($"; {blockType} is not among them", probe.Reason, StringComparison.Ordinal);
        Assert.StartsWith(NifModelProbe.LaterCutTwoCategory, refusal.Message, StringComparison.Ordinal);
        Assert.Contains($"; {blockType} is not among them", refusal.Message, StringComparison.Ordinal);
        Assert.Single(NifModelTestSupport.ReadWith(NifKf2004Fixtures.Build(
            controllerType: NifKf2004Fixtures.TransformControllerType), resolver, path: KfPath,
            options: options).Document.Animations);
    }

    /// <summary>
    ///     The legacy measure walk sizes every block exactly as the fixture wrote it (the header stores no sizes), the
    ///     decoder decodes every block strictly and completely, and the footer names the sequence (the control is
    ///     <see cref="QuadraticFloatData_ReadAsLinear_DesynchronizesTheMeasureWalk" />).
    /// </summary>
    [Theory]
    [InlineData(FloatMorph)]
    [InlineData(BoolVisibility)]
    [InlineData(Point3Color)]
    [InlineData(BsplineFloatEmitter)]
    [InlineData(BsplineTransform)]
    public void K2Kf_MeasureWalkSizesEveryBlockAsWritten(string scenario)
    {
        var bytes = Build(scenario, out var written);

        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        Assert.Equal(BlockTypes(scenario), info.Blocks.Select(static block => block.TypeName));
        Assert.Equal(written, info.Blocks.Select(static block => block.Size));
        var decoder = NifDecodingTestSupport.Open(bytes);
        Assert.Equal(new[] { 0 }, decoder.ValidateLayout().Roots.ToArray());
        for (var i = 0; i < decoder.BlockCount; i++)
        {
            var block = decoder.Decode(i, NifDecodeMode.Strict);
            Assert.True(block.IsComplete, $"{scenario}: block {i} ({block.Type}) did not decode completely.");
        }
    }

    /// <summary>
    ///     Control for the measure walk: the NiFloatData group's key type rewritten from QUADRATIC to LINEAR makes the walk
    ///     size that block 16 bytes short (two eight-byte keys instead of two sixteen-byte ones), and the footer then lies
    ///     inside the second key, so the layout no longer tiles and the decoder refuses it as invalid data.
    /// </summary>
    [Fact]
    public void QuadraticFloatData_ReadAsLinear_DesynchronizesTheMeasureWalk()
    {
        var linear = AsLinearFloatData(Build(FloatMorph), out var floatData);

        var shifted = NifParser.Parse(linear);

        Assert.NotNull(shifted);
        Assert.Equal(floatData.Size - 16, shifted.Blocks[K2DataBlock].Size);
        Assert.Throws<InvalidDataException>(() =>
            new NifBlockDecoder(NifSchema.LoadEmbedded(), shifted, linear).ValidateLayout());
    }

    /// <summary>
    ///     The K2 blocks decode through the model's views, the ones the 20.2.0.7 path uses (the one decode path, D5), to
    ///     exactly the values the fixture wrote, each view ending on its block's measured end.
    /// </summary>
    [Theory]
    [InlineData(FloatMorph)]
    [InlineData(BoolVisibility)]
    [InlineData(Point3Color)]
    [InlineData(BsplineFloatEmitter)]
    [InlineData(BsplineTransform)]
    public void K2Blocks_DecodeThroughTheOneDecodePath_ToTheWrittenValues(string scenario)
    {
        var source = new NifModelAnimationSource(NifModelAnimationReaderTestSupport.ReadState(Build(scenario)));

        var mismatches = scenario switch
        {
            FloatMorph => FloatMorphMismatches(source),
            BoolVisibility => BoolVisibilityMismatches(source),
            Point3Color => Point3ColorMismatches(source),
            BsplineFloatEmitter => BsplineFloatMismatches(source),
            BsplineTransform => BsplineTransformMismatches(source),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Not a K2 scenario.")
        };

        Assert.Empty(mismatches);
    }

    /// <summary>
    ///     Control (ii): the NiFloatData group stored QUADRATIC, read as LINEAR (its key type word rewritten, over the same
    ///     block span), fails the key pins: the second key's time is the first key's forward tangent, and the group ends 16
    ///     bytes short of the block. The stored reading passes the same pins.
    /// </summary>
    [Fact]
    public void QuadraticFloatData_ReadAsLinear_FailsTheKeyPins()
    {
        var bytes = Build(FloatMorph);
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        var block = info.Blocks[K2DataBlock];
        var linear = AsLinearFloatData(bytes, out _);

        Assert.True(NifKeyGroupReader.TryReadDataBlockView(bytes, info, block, out var stored));
        Assert.True(NifKeyGroupReader.TryReadDataBlockView(linear, info, block, out var misread));

        Assert.Empty(FloatKeyMismatches(stored, block));
        var mismatches = FloatKeyMismatches(misread, block);
        Assert.Contains("key type", mismatches);
        Assert.Contains("key 1 time", mismatches);
        Assert.Equal(Bits(FloatKeys[0].Forward), misread.TimeBits(1));
        Assert.Equal(block.DataOffset + block.Size - 16, misread.EndOffset);
    }

    /// <summary>
    ///     Control (iii), one a tiling check cannot catch: the NiBoolData group stored CONST, read as LINEAR, has the same
    ///     five-byte stride, ends exactly on its block, and yields the same times and values; only the key-type pin (CONST,
    ///     the type all 81 retail NiBoolData blocks store) rejects it. CONST holds a value to the next key; LINEAR would
    ///     ramp between them.
    /// </summary>
    [Fact]
    public void ConstBoolData_ReadAsLinear_PassesTilingButFailsTheKeyTypePin()
    {
        var bytes = Build(BoolVisibility);
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        var block = info.Blocks[K2DataBlock];
        var patched = (byte[])bytes.Clone();
        Assert.Equal(5u, BitConverter.ToUInt32(patched, block.DataOffset + 4));
        BitConverter.TryWriteBytes(patched.AsSpan(block.DataOffset + 4), 1u);

        Assert.True(NifKeyGroupReader.TryReadDataBlockView(bytes, info, block, out var stored));
        Assert.True(NifKeyGroupReader.TryReadDataBlockView(patched, info, block, out var misread));

        Assert.Equal(stored.Stride, misread.Stride);
        Assert.Equal(block.DataOffset + block.Size, misread.EndOffset);
        for (var k = 0; k < BoolKeys.Length; k++)
        {
            Assert.Equal(stored.TimeBits(k), misread.TimeBits(k));
            Assert.Equal(stored.ByteValue(k), misread.ByteValue(k));
        }

        Assert.Equal((uint)NifKeyInterpolation.Constant, stored.KeyType);
        Assert.NotEqual((uint)NifKeyInterpolation.Constant, misread.KeyType);
    }

    /// <summary>
    ///     The read: with the K1 skeleton as the explicit skeleton, the document is its four nodes and the one clip, the
    ///     transform stream bound to 'Bip01', and every K2 block classified exactly as the reader classifies the same bodies
    ///     in the 20.2.0.7 twin (kind and reason, block for block), with the reason the controller kind implies in a .kf:
    ///     a morph weight finds no morpher in a stream, a property or visibility binding cannot be verified on a nodes-only
    ///     skeleton, a particle controller is no transform, morph, property or visibility controller, and a transform
    ///     B-spline is typed into a translation curve whose control points are the stored floats. The K2 controlled block's
    ///     five strings resolve through the string palette.
    /// </summary>
    [Theory]
    [InlineData(FloatMorph)]
    [InlineData(BoolVisibility)]
    [InlineData(Point3Color)]
    [InlineData(BsplineFloatEmitter)]
    [InlineData(BsplineTransform)]
    public void K2Kf_Reads_ClassifiedAsItsVersion20207Twin(string scenario)
    {
        var resolver = NifModelKfFixtures.OneFile(ExplicitSkeleton, NifKf2004Fixtures.BuildSkeleton());
        var legacy = NifModelTestSupport.ReadWith(Build(scenario), resolver, path: KfPath, options: SkeletonOptions());
        var twin = NifModelTestSupport.ReadWith(BuildTwin(scenario), resolver, path: KfPath, options: SkeletonOptions());

        var document = legacy.Document;
        Assert.Equal(NifKf2004Fixtures.SkeletonNodeNames, document.Nodes.Select(static node => node.Name));
        var clip = Assert.Single(document.Animations);
        Assert.Equal(SequenceName, clip.Name);
        Assert.Contains(clip.TransformTracks, static track => track.NodeIndex == 1);
        Assert.Equal(BlockTypes(scenario).Length, legacy.Coverage.TotalCount);
        Assert.Equal(0, legacy.Coverage.DroppedCount);
        SceneValidation.ValidateStructure(document);

        var (kind, reason) = ExpectedInterpolatorClassification(scenario);
        var interpolator = legacy.Coverage.GetClassification(NifModelCoverage.Identity(K2InterpolatorBlock));
        Assert.Equal(kind, interpolator.Kind);
        Assert.Equal(reason, interpolator.Reason);
        for (var block = K2InterpolatorBlock; block < BlockTypes(scenario).Length; block++)
        {
            var mine = legacy.Coverage.GetClassification(NifModelCoverage.Identity(block));
            var theirs = twin.Coverage.GetClassification(NifModelCoverage.Identity(block));
            Assert.True(mine.Kind == theirs.Kind && string.Equals(mine.Reason, theirs.Reason, StringComparison.Ordinal),
                $"{scenario}: block {block} is {mine.Kind} ({mine.Reason}) at 20.0.0.4, {theirs.Kind} ({theirs.Reason}) " +
                "at 20.2.0.7.");
        }

        if (scenario is FloatMorph or BoolVisibility or Point3Color)
        {
            var data = legacy.Coverage.GetClassification(NifModelCoverage.Identity(K2DataBlock));
            Assert.Equal(interpolator.Kind, data.Kind);
            Assert.Equal(interpolator.Reason, data.Reason);
        }

        var (target, propertyType, controllerType, controllerId, interpolatorId) = Strings(scenario);
        var extras = JsonNode.Parse(clip.ExtrasJson!)!.AsObject()[NifModelAnimationExtras.Key]!.AsObject();
        var k2 = extras["controlledBlocks"]!.AsArray()[1]!.AsObject();
        Assert.Equal(K2InterpolatorBlock, (int)k2["interpolatorRef"]!);
        Assert.Equal(target, (string?)k2["nodeName"]);
        Assert.Equal(propertyType, (string?)k2["propertyType"]);
        Assert.Equal(controllerType, (string?)k2["controllerType"]);
        Assert.Equal(controllerId, (string?)k2["controllerId"]);
        Assert.Equal(interpolatorId, (string?)k2["interpolatorId"]);

        if (scenario == BsplineTransform)
        {
            AssertTranslationCurve(clip, Assert.Single(twin.Document.Animations));
        }
    }

    /// <summary>
    ///     Control: read with a skeleton whose only node is 'Bip01', the K2 target is not a skeleton node, so every binding
    ///     that resolves its target first (transform, morph, property, visibility) keeps the K2 interpolator native with
    ///     the target reason instead of the scenario's own, while the particle controller's reason, decided before any
    ///     binding, stays. The clip still reads through the 'Bip01' stream.
    /// </summary>
    [Theory]
    [InlineData(FloatMorph)]
    [InlineData(BoolVisibility)]
    [InlineData(Point3Color)]
    [InlineData(BsplineFloatEmitter)]
    [InlineData(BsplineTransform)]
    public void K2Kf_WithoutItsTarget_KeepsTheTargetReason(string scenario)
    {
        var builder = new NifTestFileBuilder(false, NifModelAnimationReaderTestSupport.Bs);
        NifModelTestSupport.AddNode(builder, builder.AddString(NifKf2004Fixtures.TargetName), []);
        var resolver = NifModelKfFixtures.OneFile(ExplicitSkeleton, builder.Build());

        var result = NifModelTestSupport.ReadWith(Build(scenario), resolver, path: KfPath, options: SkeletonOptions());

        var classification = result.Coverage.GetClassification(NifModelCoverage.Identity(K2InterpolatorBlock));
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, classification.Kind);
        var expected = scenario == BsplineFloatEmitter
            ? NifModelAnimationReasons.NotTransformBlock
            : NifModelTargetNames.TargetNotInSkeletonReason;
        Assert.Equal(expected, classification.Reason);
        Assert.NotEqual(ExpectedInterpolatorClassification(scenario).Reason,
            scenario == BsplineFloatEmitter ? null : classification.Reason);
        Assert.Single(result.Document.Animations);
    }

    /// <summary>The classification a K2 interpolator gets in a .kf read with the K1 skeleton (its target bound).</summary>
    private static (ModelSourceCoverageKind Kind, string? Reason) ExpectedInterpolatorClassification(string scenario)
    {
        return scenario switch
        {
            FloatMorph => (ModelSourceCoverageKind.NativeOnly, NifModelAnimationReasons.MorphTargetNoMorpher),
            BoolVisibility or Point3Color =>
                (ModelSourceCoverageKind.NativeOnly, NifModelAnimationReasons.SkeletonPropertyBinding),
            BsplineFloatEmitter => (ModelSourceCoverageKind.NativeOnly, NifModelAnimationReasons.NotTransformBlock),
            BsplineTransform => (ModelSourceCoverageKind.Typed, null),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Not a K2 scenario.")
        };
    }

    /// <summary>
    ///     The transform B-spline's translation: a Keyed track on 'Bip01 Pelvis' (node 2) whose degree-3 curve over
    ///     [0, 1] has the four stored control points, bit for bit, the same curve the 20.2.0.7 twin types; rotation and
    ///     scale are Constant (absent handles, authored statics).
    /// </summary>
    private static void AssertTranslationCurve(SceneAnimation clip, SceneAnimation twin)
    {
        var translation = Assert.Single(clip.TransformTracks,
            static t => t.NodeIndex == 2 && t.Property == SceneTransformProperty.Translation);
        Assert.Equal(SceneAnimationChannelState.Keyed, translation.State);
        var spline = Assert.IsType<SceneBSplineCurve>(translation.Spline);
        Assert.Equal(3, spline.Degree);
        Assert.Equal(3, spline.ComponentCount);
        Assert.Equal((int)ControlPointCount, spline.ControlPointCount);
        Assert.Equal(0f, spline.StartSeconds);
        Assert.Equal(1f, spline.StopSeconds);
        Assert.False(spline.IsQuantized);
        Assert.Equal(TranslationControlPoints.Select(Bits), spline.ControlPoints.Select(Bits));
        Assert.Equal(SceneAnimationChannelState.Constant, Assert.Single(clip.TransformTracks,
            static t => t.NodeIndex == 2 && t.Property == SceneTransformProperty.Rotation).State);
        Assert.Equal(SceneAnimationChannelState.Constant, Assert.Single(clip.TransformTracks,
            static t => t.NodeIndex == 2 && t.Property == SceneTransformProperty.Scale).State);

        var twinSpline = Assert.Single(twin.TransformTracks,
            static t => t.NodeIndex == 2 && t.Property == SceneTransformProperty.Translation).Spline;
        Assert.NotNull(twinSpline);
        Assert.Equal(twinSpline.ControlPoints.Select(Bits), spline.ControlPoints.Select(Bits));
    }

    /// <summary>The NiFloatInterpolator and NiFloatData of <see cref="NifKf2004K2Fixtures.FloatMorph" /> against the written values.</summary>
    private static List<string> FloatMorphMismatches(NifModelAnimationSource source)
    {
        var problems = new List<string>();
        var read = source.TryReadFloatInterpolator(K2InterpolatorBlock, out var scalar);
        Check(problems, read && scalar.ValueBits == InvalidFloatBits && scalar.DataRef == K2DataBlock,
            "float interpolator");
        Check(problems, source.TryReadFloatData(K2DataBlock, out var group), "float data");
        problems.AddRange(FloatKeyMismatches(group, source.State.Info.Blocks[K2DataBlock]));
        return problems;
    }

    /// <summary>The NiBoolInterpolator and NiBoolData of <see cref="NifKf2004K2Fixtures.BoolVisibility" />.</summary>
    private static List<string> BoolVisibilityMismatches(NifModelAnimationSource source)
    {
        var problems = new List<string>();
        var read = source.TryReadBoolInterpolator(K2InterpolatorBlock, out var flag);
        Check(problems, read && flag.Value == BoolInterpolatorValue && flag.DataRef == K2DataBlock, "bool interpolator");
        if (!source.TryReadBoolData(K2DataBlock, out var group))
        {
            problems.Add("bool data");
            return problems;
        }

        Check(problems, group.KeyType == (uint)NifKeyInterpolation.Constant && group.Count == BoolKeys.Length,
            "bool key type or count");
        for (var k = 0; k < Math.Min(group.Count, BoolKeys.Length); k++)
        {
            Check(problems, group.TimeBits(k) == Bits(BoolKeys[k].Time) && group.ByteValue(k) == BoolKeys[k].Value,
                $"bool key {k}");
        }

        Check(problems, group.EndOffset == source.BlockEnd(K2DataBlock), "bool data end");
        return problems;
    }

    /// <summary>The NiPoint3Interpolator and NiPosData of <see cref="NifKf2004K2Fixtures.Point3Color" />.</summary>
    private static List<string> Point3ColorMismatches(NifModelAnimationSource source)
    {
        var problems = new List<string>();
        var read = source.TryReadPoint3Interpolator(K2InterpolatorBlock, out var point);
        Check(problems, read && point.XBits == Bits(Point3Value[0]) && point.YBits == Bits(Point3Value[1]) &&
                        point.ZBits == Bits(Point3Value[2]) && point.DataRef == K2DataBlock, "point3 interpolator");
        if (!source.TryReadPosData(K2DataBlock, out var group))
        {
            problems.Add("pos data");
            return problems;
        }

        Check(problems, group.KeyType == (uint)NifKeyInterpolation.Quadratic && group.Count == PosKeys.Length,
            "pos key type or count");
        for (var k = 0; k < Math.Min(group.Count, PosKeys.Length); k++)
        {
            var (time, value, forward, backward) = PosKeys[k];
            var same = group.TimeBits(k) == Bits(time);
            for (var c = 0; c < 3; c++)
            {
                same &= group.ValueBits(k, c) == Bits(value[c]) && group.ForwardBits(k, c) == Bits(forward[c]) &&
                        group.BackwardBits(k, c) == Bits(backward[c]);
            }

            Check(problems, same, $"pos key {k}");
        }

        Check(problems, group.EndOffset == source.BlockEnd(K2DataBlock), "pos data end");
        return problems;
    }

    /// <summary>The NiBSplineCompFloatInterpolator, NiBSplineData and NiBSplineBasisData of <see cref="NifKf2004K2Fixtures.BsplineFloatEmitter" />.</summary>
    private static List<string> BsplineFloatMismatches(NifModelAnimationSource source)
    {
        var problems = new List<string>();
        if (!source.TryReadBsplineFloat(K2InterpolatorBlock, out var curve))
        {
            problems.Add("float B-spline interpolator");
        }
        else
        {
            Check(problems, curve.Compact && curve.StartTimeBits == 0 && curve.StopTimeBits == Bits(1f) &&
                            curve.SplineDataRef == K2DataBlock && curve.BasisDataRef == K2BasisBlock,
                "float B-spline clock or refs");
            Check(problems, SameWords(curve.StaticValueBits, InvalidFloatBits) && SameWords(curve.Handles, 0u) &&
                            SameWords(curve.OffsetBits, Bits(FloatOffset)) &&
                            SameWords(curve.HalfRangeBits, Bits(FloatHalfRange)), "float B-spline channel");
        }

        if (!source.TryReadBsplineData(K2DataBlock, out var store))
        {
            problems.Add("compact data");
        }
        else
        {
            Check(problems, store.ConsumedExactly && store.FloatControlPointCount == 0 &&
                            store.CompactControlPointCount == CompactControlPoints.Length, "compact data shape");
            for (var i = 0; i < Math.Min(store.CompactControlPointCount, CompactControlPoints.Length); i++)
            {
                Check(problems, store.CompactControlPoint(i) == CompactControlPoints[i], $"compact point {i}");
            }
        }

        Check(problems, source.TryReadBsplineBasis(K2BasisBlock, out var count) && count == ControlPointCount,
            "float B-spline basis");
        return problems;
    }

    /// <summary>The NiBSplineTransformInterpolator, NiBSplineData and NiBSplineBasisData of <see cref="NifKf2004K2Fixtures.BsplineTransform" />.</summary>
    private static List<string> BsplineTransformMismatches(NifModelAnimationSource source)
    {
        var problems = new List<string>();
        if (!source.TryReadBsplineTransform(K2InterpolatorBlock, out var transform))
        {
            problems.Add("transform B-spline interpolator");
        }
        else
        {
            Check(problems, !transform.Compact && transform.StartTimeBits == 0 && transform.StopTimeBits == Bits(1f) &&
                            transform.SplineDataRef == K2DataBlock && transform.BasisDataRef == K2BasisBlock,
                "transform B-spline clock or refs");
            Check(problems, SameWords(transform.StaticValueBits, InvalidFloatBits, InvalidFloatBits, InvalidFloatBits,
                Bits(1f), 0u, 0u, 0u, Bits(1f)), "transform B-spline statics");
            Check(problems, SameWords(transform.Handles, 0u, 0xFFFFu, 0xFFFFu), "transform B-spline handles");
        }

        if (!source.TryReadBsplineData(K2DataBlock, out var store))
        {
            problems.Add("float data");
        }
        else
        {
            Check(problems, store.ConsumedExactly && store.CompactControlPointCount == 0 &&
                            store.FloatControlPointCount == TranslationControlPoints.Length, "float data shape");
            for (var i = 0; i < Math.Min(store.FloatControlPointCount, TranslationControlPoints.Length); i++)
            {
                Check(problems, store.FloatControlPointBits(i) == Bits(TranslationControlPoints[i]), $"float point {i}");
            }
        }

        Check(problems, source.TryReadBsplineBasis(K2BasisBlock, out var count) && count == ControlPointCount,
            "transform B-spline basis");
        return problems;
    }

    /// <summary>Every difference between a float key group and <see cref="NifKf2004K2Fixtures.FloatKeys" />.</summary>
    private static List<string> FloatKeyMismatches(NifKeyGroupView group, BlockInfo block)
    {
        var problems = new List<string>();
        Check(problems, group.KeyType == (uint)NifKeyInterpolation.Quadratic, "key type");
        Check(problems, group.Count == FloatKeys.Length, "key count");
        for (var k = 0; k < Math.Min(group.Count, FloatKeys.Length); k++)
        {
            var (time, value, forward, backward) = FloatKeys[k];
            Check(problems, group.TimeBits(k) == Bits(time), $"key {k} time");
            Check(problems, group.ValueBits(k, 0) == Bits(value), $"key {k} value");
            if (group.HasTangents)
            {
                Check(problems, group.ForwardBits(k, 0) == Bits(forward) && group.BackwardBits(k, 0) == Bits(backward),
                    $"key {k} tangents");
            }
        }

        Check(problems, group.EndOffset == block.DataOffset + block.Size, "group end");
        return problems;
    }

    /// <summary>The fixture with its NiFloatData key type rewritten from QUADRATIC (2) to LINEAR (1).</summary>
    private static byte[] AsLinearFloatData(byte[] bytes, out BlockInfo floatData)
    {
        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        floatData = info.Blocks[K2DataBlock];
        Assert.Equal("NiFloatData", floatData.TypeName);
        var patched = (byte[])bytes.Clone();
        Assert.Equal(2u, BitConverter.ToUInt32(patched, floatData.DataOffset + 4));
        BitConverter.TryWriteBytes(patched.AsSpan(floatData.DataOffset + 4), 1u);
        return patched;
    }

    /// <summary>True when the words are exactly the expected ones, in order.</summary>
    private static bool SameWords(IReadOnlyList<uint> actual, params uint[] expected)
    {
        if (actual.Count != expected.Length)
        {
            return false;
        }

        for (var i = 0; i < expected.Length; i++)
        {
            if (actual[i] != expected[i])
            {
                return false;
            }
        }

        return true;
    }

    private static void Check(List<string> problems, bool holds, string what)
    {
        if (!holds)
        {
            problems.Add(what);
        }
    }

    private static uint Bits(float value)
    {
        return BitConverter.SingleToUInt32Bits(value);
    }

    /// <summary>The app options naming the explicit skeleton.</summary>
    private static Dictionary<string, string> SkeletonOptions()
    {
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BethesdaModelRegistration.SkeletonOption] = ExplicitSkeleton
        };
    }
}

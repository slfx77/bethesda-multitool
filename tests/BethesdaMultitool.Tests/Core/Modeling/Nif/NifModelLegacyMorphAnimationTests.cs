using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelAnimationTargetTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Independent legacy file bytes and literal curve arithmetic, without a production serialization oracle.</summary>
public sealed class NifModelLegacyMorphAnimationTests
{
    [Fact]
    public void EmbeddedLegacy_MapsConstantAndKeyedNullFallbackWithSourceClock()
    {
        var bytes = Fixture();
        var original = (byte[])bytes.Clone();
        var (state, graph) = ReadGraph(bytes);
        var result = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        var clip = Assert.Single(result.Clips);
        Assert.Empty(clip.MorphTracks);
        Assert.Equal(2, clip.MorphTargetTracks.Count);
        var constant = clip.MorphTargetTracks[0];
        var keyed = clip.MorphTargetTracks[1];
        Assert.Equal(1, constant.NodeIndex);
        Assert.Equal(0, constant.TargetIndex);
        Assert.Equal(SceneAnimationChannelState.Constant, constant.Weight.State);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(Assert.Single(constant.Weight.StaticValue!)));
        Assert.Equal(1, keyed.NodeIndex);
        Assert.Equal(1, keyed.TargetIndex);
        Assert.Equal(SceneAnimationChannelState.Keyed, keyed.Weight.State);
        Assert.Equal(SceneInterpolation.Hermite, keyed.Weight.Interpolation);
        Assert.Null(keyed.Weight.StaticValue);
        Assert.Equal(new[] { 0f, 2f }, keyed.Weight.Times);
        Assert.Equal(new uint[] { 0x80000000, 0, 0x40000000, 0x3FC00000, 0x3F800000, 0 },
            keyed.Weight.Values.Select(BitConverter.SingleToUInt32Bits));
        Assert.All(clip.MorphTargetTracks, static track =>
        {
            Assert.NotNull(track.Clock);
            Assert.Equal(2f, track.Clock.Frequency);
            Assert.Equal(0.25f, track.Clock.PhaseSeconds);
            Assert.Equal(0f, track.Clock.StartSeconds);
            Assert.Equal(2f, track.Clock.StopSeconds);
            Assert.Equal(SceneAnimationCycle.Clamp, track.Clock.Cycle);
        });
        float[] sample = [123f];
        keyed.Weight.Sample(1f, sample, TestContext.Current.CancellationToken);
        // Hermite at u=.5: .5*value1 + .125*out0 - .125*in1 = .5+.25-.1875.
        Assert.Equal(0.5625f, sample[0]);
        Assert.Equal(NifModelAnimationReasons.BaseWeight, result.Dispositions[5].Reason);
        Assert.All(new[] { 3, 6, 7, 8 }, block => Assert.True(result.Dispositions[block].IsTyped));
        var extra = NifModelAnimationReaderTestSupport.Extras(clip)["morphTracks"]!.AsArray();
        Assert.Equal(2, extra.Count);
        Assert.Equal(3, extra[1]!["controller"]!.GetValue<int>());
        Assert.Equal(7, extra[1]!["interpolator"]!.GetValue<int>());
        Assert.Equal(2, extra[1]!["morph"]!.GetValue<int>());
        Assert.Equal(1, extra[1]!["target"]!.GetValue<int>());
        Assert.Equal(original, bytes);

        var document = NifModelTestSupport.Read(bytes).Document;
        Assert.Equal(new[] { "Static", "Keyed" }, document.Meshes[0].Primitives[0].MorphTargets.Select(static t => t.Name));
        Assert.Equal(2, Assert.Single(document.Animations).MorphTargetTracks.Count);
        Assert.False(NifGeometryMorphReader.TryRead(bytes, state.Info, state.Info.Blocks[3], out _));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(0x80000000u)]
    [InlineData(0x3F000000u)]
    public void AuthoredPoseWords_AreNeverConfusedWithAbsentStorage(uint pose)
    {
        var (state, _) = ReadGraph(Fixture(constantPose: pose));
        var source = new NifModelAnimationSource(state);
        Assert.True(source.TryReadMorpherController(3, out var controller));
        Assert.Null(controller.Items[1].WeightBits);
        var mapped = NifModelAnimationMorphs.MapSlot(source, 1, 6, controller.Items[1].WeightBits);
        Assert.True(mapped.IsTyped);
        Assert.Equal(pose, BitConverter.SingleToUInt32Bits(Assert.Single(mapped.Curve!.StaticValue!)));
    }

    [Theory]
    [InlineData(0xFF7FFFFFu)]
    [InlineData(0x7F800000u)]
    [InlineData(0x7FC00001u)]
    public void MissingOrNonfinitePose_DoesNotInventZero(uint pose)
    {
        var (state, _) = ReadGraph(Fixture(constantPose: pose));
        var mapped = NifModelAnimationMorphs.MapSlot(new NifModelAnimationSource(state), 1, 6, null);
        Assert.False(mapped.IsTyped);
        Assert.Null(mapped.Curve);
        Assert.NotNull(mapped.NativeReason);
        if (pose == 0xFF7FFFFF) Assert.Equal(NifModelAnimationReasons.MorphNoValue, mapped.NativeReason);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(999)]
    public void AbsentOrInvalidReference_WithAbsentWeightStaysNative(int reference)
    {
        var (state, _) = ReadGraph(Fixture());
        var mapped = NifModelAnimationMorphs.MapSlot(new NifModelAnimationSource(state), 1, reference, null);
        Assert.False(mapped.IsTyped);
        Assert.Equal(NifModelAnimationReasons.NoInterpolator, mapped.NativeReason);
    }

    [Theory]
    [InlineData(0xFF7FFFFFu)]
    [InlineData(0x3F000000u)]
    public void KeyedPoseFallback_PreservesPresenceIndependentlyOfKeys(uint pose)
    {
        var (state, _) = ReadGraph(Fixture(keyedPose: pose));
        var mapped = NifModelAnimationMorphs.MapSlot(new NifModelAnimationSource(state), 2, 7, null);
        Assert.True(mapped.IsTyped);
        Assert.Equal(SceneAnimationChannelState.Keyed, mapped.Curve!.State);
        if (pose == 0xFF7FFFFF) Assert.Null(mapped.Curve.StaticValue);
        else Assert.Equal(pose, BitConverter.SingleToUInt32Bits(Assert.Single(mapped.Curve.StaticValue!)));
    }

    [Theory]
    [InlineData(1u, 0.25f)]
    [InlineData(2u, 0.3671875f)]
    public void KeyInterpolation_UsesIndependentPolynomialSample(uint interpolation, float expected)
    {
        var (state, _) = ReadGraph(Fixture(interpolation: interpolation));
        var mapped = NifModelAnimationMorphs.MapSlot(new NifModelAnimationSource(state), 2, 7, null);
        Assert.True(mapped.IsTyped);
        Assert.Null(mapped.Curve!.StaticValue);
        float[] sample = [0];
        mapped.Curve.Sample(0.5f, sample, TestContext.Current.CancellationToken);
        // u=.25: Linear=.25; Hermite=.15625 + .140625*2 - .046875*1.5.
        Assert.Equal(expected, sample[0]);
    }

    [Fact]
    public void SentinelPoseAndEmptyGroup_StayNativeWithoutFallback()
    {
        var (state, _) = ReadGraph(Fixture(emptyKeys: true));
        var mapped = NifModelAnimationMorphs.MapSlot(new NifModelAnimationSource(state), 2, 7, null);
        Assert.False(mapped.IsTyped);
        Assert.Equal(NifModelAnimationReasons.MorphNoValue, mapped.NativeReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NonfiniteKeyValueOrTangent_IsNotTyped(bool tangent)
    {
        var (state, _) = ReadGraph(Fixture(lastValue: tangent ? 1f : float.NaN, backward0: tangent ? float.PositiveInfinity : 2f));
        var mapped = NifModelAnimationMorphs.MapSlot(new NifModelAnimationSource(state), 2, 7, null);
        Assert.False(mapped.IsTyped);
        Assert.Null(mapped.Curve);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void LegacySlotCountMismatch_RejectsWholeController(int count)
    {
        var (state, graph) = ReadGraph(Fixture(itemCount: count));
        var result = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        Assert.Empty(result.Clips);
        Assert.Equal(NifModelAnimationReasons.LegacyMorphCountMismatch, result.Dispositions[3].Reason);
    }

    [Theory]
    [InlineData(1, 0, 12)]
    [InlineData(2, 0, 12)]
    [InlineData(0, 2, 12)]
    [InlineData(0, 0, 268)]
    public void UnqualifiedLegacyControllerSemantics_RemainNative(int morpherFlags, int alwaysUpdate, int flags)
    {
        var (state, graph) = ReadGraph(Fixture(morpherFlags: (ushort)morpherFlags, alwaysUpdate: (byte)alwaysUpdate,
            flags: (ushort)flags));
        var result = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        Assert.Empty(result.Clips);
        Assert.Equal(NifModelAnimationReasons.LegacyMorphSemantics, result.Dispositions[3].Reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedTangentOrSameCountSwappedSlots_ChangesTheExpectedCurve(bool swap)
    {
        var (state, graph) = ReadGraph(Fixture(backward0: swap ? 2f : 3f, swap: swap));
        var clip = Assert.Single(NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken).Clips);
        Assert.Equal(2, clip.MorphTargetTracks.Count);
        if (swap)
        {
            Assert.Equal(SceneAnimationChannelState.Keyed, clip.MorphTargetTracks[0].Weight.State);
            Assert.Equal(SceneAnimationChannelState.Constant, clip.MorphTargetTracks[1].Weight.State);
        }
        else
        {
            float[] sample = [0];
            clip.MorphTargetTracks[1].Weight.Sample(1f, sample, TestContext.Current.CancellationToken);
            Assert.Equal(0.6875f, sample[0]);
            Assert.NotEqual(0.5625f, sample[0]);
        }
    }

    [Fact]
    public void ControllerTrailingByte_IsRefusedByEmbeddedBinding()
    {
        var (state, graph) = ReadGraph(Fixture());
        state.Info.Blocks[3].Size++;
        var result = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        Assert.Empty(result.Clips);
        Assert.Equal(NifModelAnimationReasons.MorpherUnreadable, result.Dispositions[3].Reason);
    }

    [Fact]
    public void ControllerTrailingByte_IsAlsoRefusedBySequenceBinding()
    {
        var (state, graph) = ReadGraph(ModernSequence());
        var positive = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        Assert.Single(Assert.Single(positive.Clips).MorphTargetTracks);
        state.Info.Blocks[4].Size++;
        var refused = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        Assert.All(refused.Clips, static clip =>
        {
            Assert.Empty(clip.MorphTracks);
            Assert.Empty(clip.MorphTargetTracks);
        });
        Assert.Contains(refused.Decisions, static decision => decision.Reason == NifModelAnimationReasons.MorpherUnreadable);
    }

    [Fact]
    public void AbsoluteTargets_KeepWeightsNative()
    {
        var (state, graph) = ReadGraph(Fixture(relative: 0));
        var result = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        Assert.Empty(result.Clips);
        Assert.Equal(NifModelAnimationReasons.AbsoluteMorphTargets, result.Dispositions[3].Reason);
    }

    [Fact]
    public void Cancellation_ReachesSourceAdaptersAndWholeBinding()
    {
        var (state, graph) = ReadGraph(Fixture());
        var source = new NifModelAnimationSource(state);
        var token = new CancellationToken(canceled: true);
        Assert.Throws<OperationCanceledException>(() => source.TryReadMorpherController(3, out _, token));
        Assert.Throws<OperationCanceledException>(() => source.TryReadMorphData(4, out _, token));
        Assert.Throws<OperationCanceledException>(() => NifModelAnimationReader.ReadNif(state, graph, token));
    }

    private static byte[] Fixture(uint constantPose = 0x80000000, int itemCount = 3,
        ushort morpherFlags = 0, byte alwaysUpdate = 0, ushort flags = 12, byte relative = 1,
        float backward0 = 2f, bool swap = false, uint keyedPose = 0xFF7FFFFF, bool emptyKeys = false,
        float lastValue = 1f, uint interpolation = 2)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);
        string[] types = ["NiNode", "NiTriShape", "NiTriShapeData", "NiGeomMorpherController", "NiMorphData",
            "NiFloatInterpolator", "NiFloatData"];
        ushort[] indices = [0, 1, 2, 3, 4, 5, 5, 5, 6];
        w.Write(Encoding.ASCII.GetBytes("Gamebryo File Format, Version 20.0.0.4\n"));
        w.Write(0x14000004u); w.Write((byte)1); w.Write(11u); w.Write(9u); w.Write(11u);
        for (var i = 0; i < 3; i++) { w.Write((byte)1); w.Write((byte)0); }
        w.Write((ushort)types.Length);
        foreach (var type in types) Text(w, type);
        foreach (var index in indices) w.Write(index);
        w.Write(0u);
        Av(w, "Root", -1); w.Write(1u); w.Write(1); w.Write(0u);
        Av(w, "Face", 3); w.Write(2); w.Write(-1); w.Write((byte)0);
        // Legacy NiTriShapeData: one triangle, positions, normals, no UV/color streams.
        w.Write(0u); w.Write((ushort)3); w.Write((byte)0); w.Write((byte)0); w.Write((byte)1);
        Floats(w, 0, 0, 0, 1, 0, 0, 0, 1, 0);
        w.Write((ushort)0); w.Write((byte)1); Floats(w, 0, 0, 1, 0, 0, 1, 0, 0, 1);
        Floats(w, 0.5f, 0.5f, 0, 1); w.Write((byte)0); w.Write((ushort)0); w.Write(-1);
        w.Write((ushort)1); w.Write(3u); w.Write((byte)1);
        w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)2); w.Write((ushort)0);
        // Controller prefix37, reference-only items, independent tail count2 and exact words.
        w.Write(-1); w.Write(flags); Floats(w, 2, 0.25f, 0, 2); w.Write(1);
        w.Write(morpherFlags); w.Write(4); w.Write(alwaysUpdate); w.Write((uint)itemCount);
        for (var i = 0; i < itemCount; i++) w.Write(i switch { 0 => 5, 1 => swap ? 7 : 6, 2 => swap ? 6 : 7, _ => -1 });
        w.Write(2u); w.Write(0u); w.Write(0u);
        w.Write(3u); w.Write(3u); w.Write(relative);
        Text(w, "Base"); Floats(w, 0, 0, 0, 1, 0, 0, 0, 1, 0);
        Text(w, "Static"); Floats(w, 1, 0, 0, 1, 0, 0, 1, 0, 0);
        Text(w, "Keyed"); Floats(w, 0, 2, 0, 0, 2, 0, 0, 2, 0);
        w.Write(0xFF7FFFFFu); w.Write(-1); // Base has no value and remains ignored.
        w.Write(constantPose); w.Write(-1);
        w.Write(keyedPose); w.Write(8);
        w.Write(emptyKeys ? 0u : 2u);
        if (!emptyKeys)
        {
            w.Write(interpolation); // QUADRATIC: Forward=incoming, Backward=outgoing.
            w.Write(0f); w.Write(0f);
            if (interpolation == 2) { w.Write(0x80000000u); w.Write(backward0); }
            Floats(w, 2f, lastValue);
            if (interpolation == 2) Floats(w, 1.5f, 0f);
        }
        w.Write(1u); w.Write(0);
        return stream.ToArray();
    }

    private static byte[] ModernSequence()
    {
        var b = new NifTestFileBuilder(false, 34);
        var root = b.AddString("Root"); var face = b.AddString("Face"); var talk = b.AddString("Talk");
        var type = b.AddString("NiGeomMorpherController"); var baseName = b.AddString("Base"); var delta = b.AddString("Delta");
        b.AddBlock("NiNode", NifModelAnimationReaderTestSupport.Node(root, [1], 3));
        NifModelAnimationMorphTestSupport.AddFace(b, 1, face, 4);
        b.AddBlock("NiControllerManager", NifModelAnimationReaderTestSupport.Manager(0, [5], -1));
        b.AddBlock("NiGeomMorpherController", NifModelAnimationMorphTestSupport.Morpher(1, 6, 44, [(-1, 0f), (-1, 0f)]));
        b.AddBlock("NiControllerSequence", NifModelAnimationReaderTestSupport.Sequence(talk,
            [NifModelAnimationReaderTestSupport.Controlled(7, face, type, controller: 4, interpolatorId: delta)], manager: 3));
        b.AddBlock("NiMorphData", NifModelAnimationMorphTestSupport.MorphData(1,
            (baseName, NifModelAnimationMorphTestSupport.BaseVectors), (delta, NifModelAnimationMorphTestSupport.SmileVectors)));
        b.AddBlock("NiFloatInterpolator", NifModelAnimationMorphTestSupport.FloatInterpolator(-1, 0));
        return b.Build();
    }

    private static void Av(BinaryWriter w, string name, int controller)
    {
        Text(w, name); w.Write(0u); w.Write(controller); w.Write((ushort)14);
        Floats(w, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 1);
        w.Write(0u); w.Write(-1);
    }

    private static void Text(BinaryWriter w, string text)
    {
        var bytes = Encoding.Latin1.GetBytes(text);
        w.Write((uint)bytes.Length); w.Write(bytes);
    }

    private static void Floats(BinaryWriter w, params float[] values)
    {
        foreach (var value in values) w.Write(value);
    }
}

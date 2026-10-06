using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelAnimationTargetTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Legacy scene-manager sequence binding, distinct from the embedded controller and standalone KF paths.</summary>
public sealed class NifModelLegacyMorphSequenceTests
{
    /// <summary>Literal block lengths, raw palette/name domains, fallback absence, and clip clock all survive binding.</summary>
    [Fact]
    public void LegacySequence_BindsInlineFramesThroughPaletteBytesAndPublishesExactSourceCurves()
    {
        var fixture = NifLegacyMorphSequenceFixture.Build();
        var original = (byte[])fixture.Bytes.Clone();
        var (state, graph) = ReadGraph(fixture.Bytes);
        int[] expectedLengths = [90, 87, 122, 61, 144, 8, 8, 8, 40, 39, 122, 50];
        Assert.Equal(expectedLengths, fixture.Blocks.Select(static block => block.Bytes));
        Assert.Equal(expectedLengths, state.Info.Blocks.Select(static block => block.Size));
        Assert.Equal(fixture.Blocks.Select(static block => block.Offset),
            state.Info.Blocks.Select(static block => block.DataOffset));
        Assert.Equal(fixture.FooterOffset, state.Info.Blocks[^1].DataOffset + state.Info.Blocks[^1].Size);
        Assert.Equal(fixture.FooterOffset, state.Footer.Offset);
        Assert.Equal(8, state.Footer.Length);
        Assert.Equal(fixture.FooterOffset + 8, fixture.Bytes.Length);
        Assert.Equal(new[] { 0 }, state.Footer.Roots);
        Assert.Equal(0, state.Header.Strings.Count);

        var source = new NifModelAnimationSource(state);
        Assert.True(source.TryReadLegacySequence(10, out var sequence));
        Assert.True(sequence.TailExact);
        Assert.Equal("Talk"u8.ToArray(), sequence.NameBytes.ToArray());
        Assert.Equal("Root"u8.ToArray(), sequence.AccumRootNameBytes.ToArray());
        Assert.Equal(9, sequence.ManagerRef);
        Assert.Equal(11, sequence.StringPaletteRef);
        Assert.Equal(new uint[] { 29, 35 }, sequence.ControlledBlocks.Select(static block => block.InterpolatorIdOffset));
        Assert.Equal(new[] { 7, 6 }, sequence.ControlledBlocks.Select(static block => block.InterpolatorRef));
        Assert.All(sequence.ControlledBlocks, static block =>
        {
            Assert.Equal(3, block.ControllerRef);
            Assert.Equal(11, block.StringPaletteRef);
            Assert.Equal(0u, block.NodeNameOffset);
            Assert.Equal(5u, block.ControllerTypeOffset);
            Assert.Equal(uint.MaxValue, block.PropertyTypeOffset);
            Assert.Equal(uint.MaxValue, block.ControllerIdOffset);
        });
        Assert.True(source.TryReadMorpherController(3, out var controller));
        Assert.True(controller.ConsumedExactly);
        Assert.Equal(new uint[] { 0, 0 }, controller.LegacyUnknownWords);
        Assert.All(controller.Items, static item => Assert.Null(item.WeightBits));
        Assert.True(source.TryReadMorphData(4, out var morph));
        Assert.True(morph.ConsumedExactly);
        Assert.All(morph.FrameNames, static name => Assert.Null(name.HeaderIndex));
        Assert.Equal(new byte[] { 0x4b, 0xe9, 0x79, 0x65, 0x64 }, morph.FrameNames[2].InlineBytes!.Value.ToArray());

        var result = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        AssertExpectedSequence(Assert.Single(result.Clips));
        Assert.All(new[] { 6, 7, 8, 9, 11 }, block => Assert.True(result.Dispositions[block].IsTyped));
        var extras = NifModelAnimationReaderTestSupport.Extras(result.Clips[0]);
        var tracks = extras["morphTracks"]!.AsArray();
        Assert.Equal(2, tracks.Count);
        Assert.Equal(new[] { 1, 0 }, tracks.Select(static row => row!["controlledBlock"]!.GetValue<int>()));
        Assert.Equal(new[] { 6, 7 }, tracks.Select(static row => row!["interpolator"]!.GetValue<int>()));
        Assert.Equal(new[] { 1, 2 }, tracks.Select(static row => row!["morph"]!.GetValue<int>()));
        Assert.Equal(11, extras["stringPalette"]!["sequencePalette"]!.GetValue<int>());

        // The full reader must publish the same sequence, with source morph names still in original order.
        var document = NifModelTestSupport.Read(fixture.Bytes).Document;
        AssertExpectedSequence(Assert.Single(document.Animations));
        Assert.Equal(new[] { "Static", NifLegacyMorphSequenceFixture.KeyedName },
            document.Meshes[0].Primitives[0].MorphTargets.Select(static target => target.Name));
        Assert.False(NifGeometryMorphReader.TryRead(fixture.Bytes, state.Info, state.Info.Blocks[3], out _));
        Assert.Equal(original, fixture.Bytes);
    }

    /// <summary>Each exact-span gate refuses short and overlong extents after the independent positive graph read.</summary>
    [Theory]
    [InlineData(3, -1)]
    [InlineData(3, 1)]
    [InlineData(4, -1)]
    [InlineData(4, 1)]
    [InlineData(10, -1)]
    [InlineData(10, 1)]
    public void LegacySequence_InexactControllerMorphOrSequenceExtentNeverPublishesMorphTracks(int block, int delta)
    {
        var fixture = NifLegacyMorphSequenceFixture.Build();
        var original = (byte[])fixture.Bytes.Clone();
        var (state, graph) = ReadGraph(fixture.Bytes);
        AssertExpectedSequence(Assert.Single(NifModelAnimationReader.ReadNif(state, graph,
            TestContext.Current.CancellationToken).Clips));
        state.Info.Blocks[block].Size += delta;
        var result = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        Assert.All(result.Clips, static clip =>
        {
            Assert.Empty(clip.MorphTracks);
            Assert.Empty(clip.MorphTargetTracks);
        });
        var reason = block switch
        {
            3 => NifModelAnimationReasons.MorpherUnreadable,
            4 => NifModelAnimationReasons.MorphDataUnreadable,
            _ => delta < 0 ? NifModelAnimationReasons.SequenceUnreadable : NifModelAnimationReasons.SequenceNotExact
        };
        Assert.Contains(result.Decisions, decision => decision.Reason == reason);
        if (block == 10)
        {
            Assert.Empty(result.Clips);
        }
        Assert.Equal(original, fixture.Bytes);
    }

    /// <summary>Mid-entry offsets are unresolved; they cannot become fabricated frame zero or fallback weights.</summary>
    [Fact]
    public void LegacySequence_UnresolvedPaletteFrameNamesPublishNoMorphChannels()
    {
        var fixture = NifLegacyMorphSequenceFixture.Build(unresolvedNames: true);
        var original = (byte[])fixture.Bytes.Clone();
        var (state, graph) = ReadGraph(fixture.Bytes);
        var result = NifModelAnimationReader.ReadNif(state, graph, TestContext.Current.CancellationToken);
        var clip = Assert.Single(result.Clips);
        Assert.Empty(clip.MorphTracks);
        Assert.Empty(clip.MorphTargetTracks);
        var refused = result.Decisions.Where(static decision =>
            decision.SourceBlock == 10 && decision.Reason == NifModelAnimationReasons.MorphFrameUnresolved).ToArray();
        Assert.Equal(new[] { (7, 0), (8, 0), (6, 1) },
            refused.Select(static decision => (decision.Block, decision.ControlledBlock)));
        Assert.False(result.Dispositions[6].IsTyped);
        Assert.False(result.Dispositions[7].IsTyped);
        Assert.Equal(original, fixture.Bytes);
    }

    /// <summary>Equal counts and references cannot hide a changed binding; names, not slot ordinals, select targets.</summary>
    [Fact]
    public void LegacySequence_SameCountSwappedPaletteBindingsSwapCurvesBetweenTargets()
    {
        var fixture = NifLegacyMorphSequenceFixture.Build(swapBindingNames: true);
        var (state, graph) = ReadGraph(fixture.Bytes);
        var clip = Assert.Single(NifModelAnimationReader.ReadNif(state, graph,
            TestContext.Current.CancellationToken).Clips);
        Assert.Empty(clip.MorphTracks);
        Assert.Equal(2, clip.MorphTargetTracks.Count);
        Assert.Equal(0, clip.MorphTargetTracks[0].TargetIndex);
        Assert.Equal(SceneAnimationChannelState.Keyed, clip.MorphTargetTracks[0].Weight.State);
        Assert.Null(clip.MorphTargetTracks[0].Weight.StaticValue);
        Assert.Equal(1, clip.MorphTargetTracks[1].TargetIndex);
        Assert.Equal(SceneAnimationChannelState.Constant, clip.MorphTargetTracks[1].Weight.State);
        Assert.Equal(0x80000000u,
            BitConverter.SingleToUInt32Bits(Assert.Single(clip.MorphTargetTracks[1].Weight.StaticValue!)));
    }

    /// <summary>Checks original scalar bits and an independently calculated cubic sample, never reader-generated expectations.</summary>
    private static void AssertExpectedSequence(SceneAnimation clip)
    {
        Assert.Equal("Talk", clip.Name);
        var clock = Assert.IsType<SceneAnimationClock>(clip.Clock);
        Assert.Equal(3f, clock.Frequency);
        Assert.Equal(0f, clock.PhaseSeconds);
        Assert.Equal(0f, clock.StartSeconds);
        Assert.Equal(2f, clock.StopSeconds);
        Assert.Equal(SceneAnimationCycle.Clamp, clock.Cycle);
        Assert.Empty(clip.MorphTracks);
        Assert.Equal(2, clip.MorphTargetTracks.Count);
        Assert.All(clip.MorphTargetTracks, static track =>
        {
            Assert.Equal(1, track.NodeIndex);
            Assert.Null(track.Clock);
        });
        var constant = clip.MorphTargetTracks[0];
        Assert.Equal(0, constant.TargetIndex);
        Assert.Equal(SceneAnimationChannelState.Constant, constant.Weight.State);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(Assert.Single(constant.Weight.StaticValue!)));
        var keyed = clip.MorphTargetTracks[1];
        Assert.Equal(1, keyed.TargetIndex);
        Assert.Equal(SceneAnimationChannelState.Keyed, keyed.Weight.State);
        Assert.Equal(SceneInterpolation.Hermite, keyed.Weight.Interpolation);
        Assert.Null(keyed.Weight.StaticValue);
        Assert.Equal(new[] { 0f, 2f }, keyed.Weight.Times);
        Assert.Equal(new uint[] { 0x80000000, 0, 0x40000000, 0x3fc00000, 0x3f800000, 0 },
            keyed.Weight.Values.Select(BitConverter.SingleToUInt32Bits));
        float[] sampled = [123f];
        keyed.Weight.Sample(1f, sampled, TestContext.Current.CancellationToken);
        // u=.5: .5*1 + .125*2 - .125*1.5 = .5625, using authored key/tangent values.
        Assert.Equal(0.5625f, sampled[0]);
    }
}

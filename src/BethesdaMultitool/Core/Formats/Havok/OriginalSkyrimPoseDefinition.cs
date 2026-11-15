// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Immutable selected neutral-generator operations, with frozen actor inputs and owned decoded sources.</summary>
/// <remarks>This is the bounded continuation of initial-pose preparation, not a gameplay behavior interpreter.</remarks>
/// <param name="Nodes">Owned operations in child-before-parent order; child references are earlier node indexes.</param>
/// <param name="Clips">One clock definition per unique active leaf, indexed by each clip node's clock reference.</param>
/// <param name="RootNode">Index of the complete composed output in <paramref name="Nodes" />.</param>
/// <param name="EndExclusive">Earliest unhandled event in elapsed seconds; positive infinity when all emitted events are qualified external requests without an AI response.</param>
/// <param name="SelectionTrace">Owned source and selection identities explaining the chosen neutral graph.</param>
/// <param name="Exclusions">Authored behavior deliberately outside this prepared continuation.</param>
internal sealed record OriginalSkyrimPoseDefinition(
    ImmutableArray<OriginalSkyrimPoseDefinition.Node> Nodes,
    ImmutableArray<OriginalSkyrimPoseDefinition.ClipTiming> Clips,
    int RootNode,
    float EndExclusive,
    ImmutableArray<string> SelectionTrace,
    ImmutableArray<string> Exclusions)
{
    /// <summary>Finite timeline horizon: the longest authored leaf period, capped by any unhandled event.</summary>
    /// <remarks>This is a display and stop horizon, not a common period or a reason to reset other leaves.</remarks>
    internal float PresentationDuration => Clips.IsDefaultOrEmpty ? float.NaN :
        Math.Min(EndExclusive, Clips.Max(clip => OriginalSkyrimLoopingClipClock.GetLength(
            clip.Duration, clip.CropStart, clip.CropEnd, clip.ClockProfile)));

    /// <summary>Instantiates independent source clocks; no archive reader or source lease is retained.</summary>
    /// <param name="cancellationToken">Cancels construction and sampling of the initial composed output.</param>
    /// <returns>A fresh playback whose clocks start at their authored crop boundaries and share no mutable state.</returns>
    /// <exception cref="InvalidDataException">A clip interval or initial composed output is invalid.</exception>
    /// <exception cref="NotSupportedException">An active composition requires unqualified behavior.</exception>
    /// <exception cref="OperationCanceledException">Initial sampling was canceled.</exception>
    internal OriginalSkyrimPosePlayback CreatePlayback(CancellationToken cancellationToken = default) => new(this, cancellationToken);

    /// <summary>Qualified unit-speed looping-control activation values for one unique active leaf.</summary>
    /// <param name="Duration">Finite positive duration of the original source clip.</param>
    /// <param name="CropStart">Finite nonnegative time removed from the clip's beginning.</param>
    /// <param name="CropEnd">Finite nonnegative time removed from the clip's end.</param>
    /// <param name="FirstEventTime">First unhandled event in source-local time, or positive infinity when none applies.</param>
    /// <param name="ClockProfile">Executable clock arithmetic; selecting it does not qualify behavior continuation.</param>
    internal sealed record ClipTiming(float Duration, float CropStart, float CropEnd, float FirstEventTime = float.PositiveInfinity,
        SkyrimClipClockProfile ClockProfile = SkyrimClipClockProfile.OriginalSkyrim);

    /// <summary>One topologically ordered operation; repeated authored pointers share its index.</summary>
    internal abstract record Node
    {
        /// <summary>Evaluates one prepared operation without changing source clocks or earlier node samples.</summary>
        /// <param name="samples">Current update's samples, populated only at earlier child-node indexes.</param>
        /// <param name="localTimes">Staged source-local times, indexed by the definition's clip clocks.</param>
        /// <param name="cancellationToken">Cancels source sampling or composition before playback publication.</param>
        /// <returns>An immutable sample; unchanged immutable child track arrays may be shared.</returns>
        /// <exception cref="InvalidDataException">The source sample or a required composition input is invalid.</exception>
        /// <exception cref="NotSupportedException">The active result requires unqualified composition behavior.</exception>
        /// <exception cref="OperationCanceledException">Evaluation was canceled.</exception>
        internal abstract Havok2010SplineSample Evaluate(Havok2010SplineSample[] samples, float[] localTimes,
            CancellationToken cancellationToken);
    }

    /// <summary>Samples all raw transform and float tracks at this leaf's own source clock.</summary>
    /// <param name="Sampler">Prepared source sampler owning its decoded clip data.</param>
    /// <param name="Clock">Index of this leaf's unique source clock.</param>
    internal sealed record ClipNode(Havok2010SplineSampler Sampler, int Clock) : Node
    {
        /// <inheritdoc />
        internal override Havok2010SplineSample Evaluate(Havok2010SplineSample[] samples, float[] localTimes,
            CancellationToken cancellationToken) => Sampler.Sample(localTimes[Clock], cancellationToken);
    }

    /// <summary>One authored ordered blend layer and its independently retained track binding.</summary>
    /// <param name="Child">Earlier node index providing this layer's sample.</param>
    /// <param name="Binding">Authored transform-track binding and blend hint.</param>
    /// <param name="Weight">Frozen layer weight admitted by initial-pose preparation.</param>
    /// <param name="Mask">Authored bone weights, or an empty array when the layer has no mask.</param>
    internal sealed record Layer(int Child, Havok2010AnimationBinding Binding, float Weight, ImmutableArray<float> Mask);

    /// <summary>Uses the same qualified raw normal/additive mixer as the initial pose.</summary>
    /// <param name="Layers">Active layers in their authored mixing order.</param>
    /// <param name="NormalChild">Earlier normal-child node whose float tracks supply the composed output.</param>
    /// <param name="ReferencePose">Complete authored skeleton reference transforms.</param>
    /// <param name="Threshold">Authored reference-pose weight threshold.</param>
    internal sealed record BlendNode(ImmutableArray<Layer> Layers, int NormalChild,
        ImmutableArray<Havok2010ReferenceTransform> ReferencePose, float Threshold) : Node
    {
        /// <inheritdoc />
        internal override Havok2010SplineSample Evaluate(Havok2010SplineSample[] samples, float[] localTimes,
            CancellationToken cancellationToken)
        {
            var normal = samples[NormalChild];
            var layers = ImmutableArray.CreateBuilder<Havok2010PoseLayer>(Layers.Length);
            foreach (var layer in Layers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sample = samples[layer.Child];
                if (layer.Binding.BlendHint == 0 && !normal.Floats.SequenceEqual(sample.Floats))
                    throw new NotSupportedException("Independently varying normal float channels are not qualified for the neutral preview.");
                layers.Add(new(sample.Transforms, layer.Binding, layer.Weight, layer.Mask));
            }
            return new(Havok2010PoseMixer.MixTransforms(ReferencePose, layers.MoveToImmutable(), Threshold, cancellationToken), normal.Floats);
        }
    }

    /// <summary>Retains the authored constant offset input; elapsed time advances only the basis.</summary>
    /// <param name="Basis">Earlier node providing the complete normal pose and retained float tracks.</param>
    /// <param name="Offset">Prepared source offset operation.</param>
    /// <param name="Presence">Qualified basis-transform presence by bone.</param>
    /// <param name="Variable">Frozen actor input selecting the offset within its authored range.</param>
    /// <param name="RangeStart">Authored beginning of the offset range.</param>
    /// <param name="RangeEnd">Authored end of the offset range.</param>
    internal sealed record OffsetNode(int Basis, Havok2010OffsetPose Offset, ImmutableArray<bool> Presence,
        float Variable, float RangeStart, float RangeEnd) : Node
    {
        /// <inheritdoc />
        internal override Havok2010SplineSample Evaluate(Havok2010SplineSample[] samples, float[] localTimes,
            CancellationToken cancellationToken)
        {
            var basis = samples[Basis];
            return new(Offset.ApplyFresh(basis.Transforms, Presence, Variable, RangeStart, RangeEnd, cancellationToken), basis.Floats);
        }
    }

    /// <summary>One child replacement and its complete binary bone mask.</summary>
    /// <param name="Child">Earlier node providing replacement transforms in complete bone order.</param>
    /// <param name="Mask">Binary bone mask; positive entries replace translation and rotation only.</param>
    internal sealed record Replacement(int Child, ImmutableArray<float> Mask);

    /// <summary>Copies authored child translation/rotation only, retaining basis scale and visibility tracks.</summary>
    /// <param name="Basis">Earlier complete normal-pose node providing retained scale and float tracks.</param>
    /// <param name="Replacements">Child replacements applied in authored order.</param>
    internal sealed record BoneSwitchNode(int Basis, ImmutableArray<Replacement> Replacements) : Node
    {
        /// <inheritdoc />
        internal override Havok2010SplineSample Evaluate(Havok2010SplineSample[] samples, float[] localTimes,
            CancellationToken cancellationToken)
        {
            var basis = samples[Basis];
            var transforms = basis.Transforms.ToBuilder();
            foreach (var replacement in Replacements)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var child = samples[replacement.Child];
                for (var bone = 0; bone < transforms.Count; bone++)
                {
                    if (replacement.Mask[bone] > 0)
                        transforms[bone] = transforms[bone] with
                        {
                            Translation = child.Transforms[bone].Translation,
                            Rotation = child.Transforms[bone].Rotation
                        };
                }
            }
            return new(transforms.ToImmutable(), basis.Floats);
        }
    }
}

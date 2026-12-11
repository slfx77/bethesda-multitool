using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Projects one proven MatFX channel into an independently timed scene material clip.</summary>
internal sealed class OblivionPspUvPlayback(OblivionPspUvAnimation animation, int trackIndex,
    SceneCurve? u, SceneCurve? v)
{
    private const string ClipPrefix = "MatFX UV: ";

    private static readonly SceneBlendTerm SourceAlpha = new(Vector4.Zero, Vector4.One, SceneBlendInput.SourceAlpha);
    private static readonly SceneBlendTerm InverseSourceAlpha = new(Vector4.One, -Vector4.One, SceneBlendInput.SourceAlpha);
    private static readonly SceneBlendEquation Replace = new(SceneBlendTerm.One, SceneBlendTerm.Zero);
    private static readonly SceneBlendState NoBlend = new(Replace, Replace, false);
    private static readonly SceneBlendState AlphaBlend = new(new SceneBlendEquation(SourceAlpha, InverseSourceAlpha),
        new SceneBlendEquation(SceneBlendTerm.One, InverseSourceAlpha));
    private static readonly SceneBlendState Additive = new(new SceneBlendEquation(SourceAlpha, SceneBlendTerm.One),
        new SceneBlendEquation(SceneBlendTerm.One, SceneBlendTerm.One));
    private static readonly SceneAlphaTest NoAlphaTest = new(SceneCompareFunction.Always, 0, enabled: false);

    public OblivionPspUvAnimation Animation { get; } = animation;

    public int TrackIndex { get; } = trackIndex;

    /// <summary>Builds the animated delta after baking the first exact affine UV transform into the mesh.</summary>
    public static OblivionPspUvPlayback? TryCreate(OblivionPspUvAnimation animation, int trackIndex, SceneAlphaMode mode)
    {
        var keys = animation.Tracks[trackIndex];
        if (keys.Count < 2 || mode is not (SceneAlphaMode.Opaque or SceneAlphaMode.Mask or SceneAlphaMode.Blend
                or SceneAlphaMode.Additive))
        {
            return null;
        }

        var first = keys[0].Parameters;
        if (keys.Any(key => key.Parameters.Angle != first.Angle || key.Parameters.Scale != first.Scale ||
                            key.Parameters.Shear != first.Shear))
        {
            // The shared texture channel can scroll a baked basis. A changing PSP affine basis needs another route.
            return null;
        }

        var initial = OblivionPspMatFxUvTransform.FromParameters(first).Position;
        var offsets = keys.Select(key => OblivionPspMatFxUvTransform.FromParameters(key.Parameters).Position - initial)
            .ToArray();
        if (offsets.Any(static offset => !float.IsFinite(offset.X) || !float.IsFinite(offset.Y)))
        {
            return null;
        }

        var times = keys.Select(static key => key.Time).ToArray();
        var u = offsets.Any(static offset => offset.X != 0)
            ? new SceneCurve(1, times, offsets.Select(static offset => offset.X)) : null;
        var v = offsets.Any(static offset => offset.Y != 0)
            ? new SceneCurve(1, times, offsets.Select(static offset => offset.Y)) : null;
        return u is null && v is null ? null : new OblivionPspUvPlayback(animation, trackIndex, u, v);
    }

    /// <summary>Declares the exact portable layer identity targeted by the property curves.</summary>
    public static SceneMaterial CreateMaterial(string name, SceneTextureBinding binding, SceneAlphaMode mode,
        float alphaCutoff, bool doubleSided)
    {
        var blend = mode switch
        {
            SceneAlphaMode.Blend => AlphaBlend,
            SceneAlphaMode.Additive => Additive,
            _ => NoBlend
        };
        var alphaTest = mode == SceneAlphaMode.Mask
            ? new SceneAlphaTest(SceneCompareFunction.GreaterEqual, alphaCutoff)
            : NoAlphaTest;
        return new SceneMaterial(name, Vector4.One, binding, mode, alphaCutoff, doubleSided, unlit: true)
        {
            Source = new SceneMaterialSource(Vector4.One, true, SceneLightingModel.Lambert,
                [NifModelLayerAlgebra.Modulate(SceneTextureLayerRole.BaseColor, binding)]),
            RenderState = new SceneRenderState(blend, alphaTest)
        };
    }

    public SceneAnimation CreateClip(int materialIndex)
    {
        var tracks = new List<ScenePropertyTrack>(2);
        if (u is not null)
        {
            tracks.Add(new ScenePropertyTrack(new ScenePropertyTarget(ScenePropertyKind.LayerOffsetU, materialIndex, 0), u));
        }

        if (v is not null)
        {
            tracks.Add(new ScenePropertyTrack(new ScenePropertyTarget(ScenePropertyKind.LayerOffsetV, materialIndex, 0), v));
        }

        return new SceneAnimation(ClipPrefix + Animation.Name, [], durationSeconds: Animation.Duration, propertyTracks: tracks);
    }

    public static SceneAnimationTimeline? Timeline(ModelDocument document)
    {
        var clips = new List<SceneAnimationTimelineClip>();
        for (var index = 0; index < document.Animations.Count; index++)
        {
            var clip = document.Animations[index];
            if (clip.Name.StartsWith(ClipPrefix, StringComparison.Ordinal) && clip.DurationSeconds is > 0)
            {
                if (clips.Count == SceneAnimationTimeline.MaximumClips)
                {
                    return null;
                }

                clips.Add(new SceneAnimationTimelineClip(index, clip.DurationSeconds, loop: true));
            }
        }

        return clips.Count == 0 ? null : new SceneAnimationTimeline(document, clips);
    }
}

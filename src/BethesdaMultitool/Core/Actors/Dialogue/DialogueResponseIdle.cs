using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Resolves a selected Fallout response's explicit IDLE against the same sources and actor as its lip.</summary>
internal static class DialogueResponseIdle
{
    internal static BethesdaViewerAnimationClip? Bind(uint? formId, LoadOrderSelectionView selection,
        AssetSourcePlan? plan, BethesdaViewerScene scene, CancellationToken token)
    {
        if (formId is null or 0 || plan is null ||
            selection.Records.Game is not (BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout3))
            return null;
        var definitions = selection.Records.IdleAnimations.Where(record => record.FormId == formId).Take(2).ToArray();
        if (definitions.Length != 1 || definitions[0].ModelPath is not { Length: > 0 } model ||
            !model.EndsWith(".kf", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            var path = AssetSelectionSession.Normalize(model);
            if (!path.StartsWith(@"meshes\", StringComparison.OrdinalIgnoreCase)) path = @"meshes\" + path;
            using var assets = new AssetSelectionSession(plan, token);
            var bytes = assets.Read(path, BethesdaViewerKfAnimationBinder.MaximumPayloadBytes, token).Value;
            if (bytes is null) return null;
            var result = BethesdaViewerKfAnimationBinder.ParseAndBind(bytes, scene, path);
            if (result.AcceptedClips.Count != 1) return null;
            var clip = result.AcceptedClips[0];
            if (clip.NodeTracks.Length == 0 || clip.MorphWeightTracks.Length != 0 ||
                clip.GeometryMorphTracks is { Length: > 0 }) return null;
            BethesdaViewerActorIdleAnimation.ApplyRigidFollow(scene);
            return clip;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or
            OverflowException or NotSupportedException or UnauthorizedAccessException)
        {
            Logger.Instance.Warn("Dialogue idle {0:X8} could not be prepared: {1}", formId, error.Message);
            return null;
        }
    }
}

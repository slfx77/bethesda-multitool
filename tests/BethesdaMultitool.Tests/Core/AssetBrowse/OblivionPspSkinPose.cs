using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Where a scene's skinned vertices are, stored and posed: the weighted sum of the bones' places.</summary>
internal static class OblivionPspSkinPose
{
    /// <summary>Every vertex of every skinned part.</summary>
    /// <param name="scene">The scene.</param>
    /// <param name="clip">The clip, or null for the skeleton at rest.</param>
    /// <param name="time">Seconds into the clip.</param>
    /// <returns>The stored and the posed positions, in the viewer's frame.</returns>
    public static List<(Vector3 Stored, Vector3 Posed)> Positions(BethesdaViewerScene scene,
        BethesdaViewerAnimationClip? clip, float time)
    {
        var worlds = scene.Nodes.Select(static node => node.WorldTransform).ToArray();
        if (clip is not null)
        {
            BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(
                [.. scene.Nodes.Select(static node => node.LocalTransform)],
                [.. scene.Nodes.Select(static node => node.ParentIndex)], clip, null)!.EvaluateNodeWorlds(time, worlds);
        }

        var result = new List<(Vector3, Vector3)>();
        foreach (var part in scene.MeshParts.Where(static part => part.Skin is not null))
        {
            var skin = part.Skin!;
            for (var vertex = 0; vertex < skin.PerVertexInfluences.Length; vertex++)
            {
                var stored = new Vector3(part.Submesh.Positions.AsSpan(vertex * 3, 3));
                var posed = Vector3.Zero;
                foreach (var (bone, weight) in skin.PerVertexInfluences[vertex])
                {
                    posed += weight * Vector3.Transform(stored,
                        skin.InverseBindMatrices[bone] * worlds[skin.JointNodeIndices[bone]]);
                }

                result.Add((stored, posed));
            }
        }

        return result;
    }
}

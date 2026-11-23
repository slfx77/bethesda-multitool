using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>Finds geometry affected by the selected tracks, weapon events and stitched neighbours.</summary>
internal static class BethesdaViewerAnimatedParts12
{
    internal static bool[] ResolveAffectedNodes(
        DecodedBethesdaViewerScene12 scene,
        BethesdaViewerAnimationClip? clip,
        BethesdaViewerHavokAnimation? havok)
    {
        var affected = new bool[scene.Nodes.Count];
        clip?.WeaponPose?.MarkAffected(affected);
        foreach (var track in clip?.NodeTracks ?? [])
        {
            if ((uint)track.NodeIndex < (uint)affected.Length)
            {
                affected[track.NodeIndex] = true;
            }
        }
        if (havok is not null)
        {
            foreach (var node in havok.BoundNodeIndices)
            {
                affected[node] = true;
            }
            foreach (var node in havok.VisibilityNodeIndices)
            {
                affected[node] = true;
            }
        }

        for (var nodeIndex = 0; nodeIndex < scene.Nodes.Count; nodeIndex++)
        {
            var parentIndex = scene.Nodes[nodeIndex].ParentIndex;
            if (parentIndex is int parent && (uint)parent < (uint)nodeIndex && affected[parent])
            {
                affected[nodeIndex] = true;
            }
        }

        return affected;
    }

    internal static bool[] ResolveAffectedParts(
        DecodedBethesdaViewerScene12 scene,
        bool[] affectedNodes)
    {
        var affected = new bool[scene.MeshParts.Count];
        for (var partIndex = 0; partIndex < scene.MeshParts.Count; partIndex++)
        {
            var part = scene.MeshParts[partIndex];
            if (part.Skin is { } skin)
            {
                affected[partIndex] = skin.JointNodeIndices.Any(
                    nodeIndex => (uint)nodeIndex < (uint)affectedNodes.Length && affectedNodes[nodeIndex]);
            }
            else
            {
                var nodeIndex = part.NodeIndex ?? BethesdaViewerScene.RootNodeIndex;
                affected[partIndex] = (uint)nodeIndex < (uint)affectedNodes.Length &&
                                      affectedNodes[nodeIndex];
            }
        }

        return affected;
    }

    internal static void ExpandBoundaryClosure(
        DecodedBethesdaViewerScene12 scene,
        bool[] affectedParts)
    {
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var group in scene.BoundaryStitchGroups)
            {
                var touchesAnimation = group.Vertices.Any(address =>
                    (uint)address.MeshPartIndex < (uint)affectedParts.Length &&
                    affectedParts[address.MeshPartIndex]);
                if (!touchesAnimation)
                {
                    continue;
                }

                foreach (var address in group.Vertices)
                {
                    if ((uint)address.MeshPartIndex < (uint)affectedParts.Length &&
                        !affectedParts[address.MeshPartIndex])
                    {
                        affectedParts[address.MeshPartIndex] = true;
                        changed = true;
                    }
                }
            }
        }
    }
}

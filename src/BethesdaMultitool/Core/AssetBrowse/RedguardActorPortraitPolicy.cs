using System.Numerics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Which Redguard actors are framed as portraits, and where a rest mesh's head is. A Redguard actor is one
///     vertex-animated <c>.3DC</c> frame with no skeleton (docs/formats/redguard-rg-exe-3dc-20261028.md), so the
///     bone-bound <see cref="BethesdaActorPortraitPolicy" /> cannot bind it and its tile kept the whole-model frame.
///     Placed labels distinguish speaking creatures from people and identify the prisoner's lying pose.
///     Other speakers and sword users retain their upright head-and-shoulders fit.
///     The band follows the long axis from shoulders to crown in the authored rest mesh.
///
///     <para>
///         The portrait camera looks <see cref="BethesdaActorPortraitPolicy.AzimuthDegrees" /> off the actor's +Y front
///         at eye level. That a Redguard rest mesh faces +Y is Inferred from the whole-model tiles, where BRENNAN and AVIK
///         face the lower left, the +Y side of the (-1, 1, 1) tile eye.
///     </para>
/// </summary>
internal static class RedguardActorPortraitPolicy
{
    /// <summary>
    ///     The share of the posed height, from the top, that a portrait frames: two ninths, the head and upper shoulders
    ///     (about one and two-thirds heads) of a figure about seven and a half heads tall.
    /// </summary>
    internal const float PortraitShareOfHeight = 2f / 9f;

    /// <summary>
    ///     How much taller than wide a figure must be to be framed as a portrait: a standing person with the arms down is
    ///     about four times taller than wide; a ball, a dragon or a dog is not.
    /// </summary>
    internal const float MinimumUprightRatio = 1.8f;

    /// <summary>The groups that make an actor a person: it speaks, or it draws a sword.</summary>
    internal static IReadOnlyList<string> PersonGroups { get; } =
        ["anim_talk1", "anim_talk2", "anim_talk3", "anim_draw_sword"];

    /// <summary>Whether an actor that owns these RAGR groups is a person.</summary>
    /// <param name="groupIds">The actor's RAGR group ids.</param>
    /// <param name="names">The install's group names.</param>
    /// <returns>True when it owns a speech or sword-drawing group.</returns>
    internal static bool IsPerson(IReadOnlyCollection<ushort> groupIds, RedguardAnimationGroupNames names)
    {
        ArgumentNullException.ThrowIfNull(groupIds);
        ArgumentNullException.ThrowIfNull(names);
        foreach (var group in PersonGroups)
        {
            if (names.TryGetId(group, out var id) && groupIds.Contains(id))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Resolve the actor tile from its placed label and authored rest pose.</summary>
    internal static bool TryResolveActor(RedguardActorModel actor, RedguardAnimationGroupNames? groups,
        BethesdaViewerScene scene, out BethesdaViewerBounds region, out bool lyingOnBack)
    {
        region = default;
        lyingOnBack = false;
        switch (actor.Label.ToUpperInvariant())
        {
            case "VILEDOG":
            case "DRAGON":
            case "DRBOT01":
            case "DRBOT02":
            case "DRBOT03":
                return false;
            case "PRISONER" when string.Equals(actor.Mesh, "PRISA001", StringComparison.OrdinalIgnoreCase) &&
                                 actor.Frame == 1:
                // CATACOMB group zero. The head (TEXTURE.432 records 7, 8 and 11) is at minimum viewer Y.
                lyingOnBack = true;
                break;
            case "ISZARA":
            case "OGRE":
                break;
            default:
                return groups is not null && IsPerson(actor.GroupIds, groups) &&
                       TryResolvePortraitRegion(scene, out region);
        }

        return TryResolveBand(scene, lyingOnBack, requireUpright: false, out region);
    }

    /// <summary>
    ///     The portrait region of a still scene: the vertices of its rest parts (all parts when it states no rest count)
    ///     at or above <c>top - height * PortraitShareOfHeight</c>, in the frame <see cref="BethesdaViewerScene.Bounds" />
    ///     is in (each part's node world transform), the region running the full band height.
    /// </summary>
    /// <param name="scene">A still scene with finite bounds and no animation clip.</param>
    /// <param name="region">The region, inside the scene's bounds, on success.</param>
    /// <returns>
    ///     False for an animated scene, missing or flat bounds, a figure that is not upright, fewer than three band
    ///     vertices, or no width.
    /// </returns>
    internal static bool TryResolvePortraitRegion(BethesdaViewerScene scene, out BethesdaViewerBounds region)
        => TryResolveBand(scene, lyingOnBack: false, requireUpright: true, out region);

    private static bool TryResolveBand(BethesdaViewerScene scene, bool lyingOnBack, bool requireUpright,
        out BethesdaViewerBounds region)
    {
        ArgumentNullException.ThrowIfNull(scene);
        region = default;
        if (scene.AnimationClips.Count != 0 || scene.Bounds is not { IsFinite: true } complete ||
            !(complete.Size.Z > 0f) ||
            requireUpright && complete.Size.Z < MinimumUprightRatio * MathF.Max(complete.Size.X, complete.Size.Y))
        {
            return false;
        }

        var floor = lyingOnBack
            ? -complete.Minimum.Y - complete.Size.Y * PortraitShareOfHeight
            : complete.Maximum.Z - complete.Size.Z * PortraitShareOfHeight;
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        var count = 0;
        var parts = Math.Min(scene.RestMeshPartCount ?? scene.MeshParts.Count, scene.MeshParts.Count);
        for (var index = 0; index < parts; index++)
        {
            var part = scene.MeshParts[index];
            var node = part.NodeIndex ?? BethesdaViewerScene.RootNodeIndex;
            if ((uint)node >= (uint)scene.Nodes.Count)
            {
                return false;
            }

            var world = scene.Nodes[node].WorldTransform;
            var positions = part.Submesh.Positions;
            for (var at = 0; at + 2 < positions.Length; at += 3)
            {
                var point = Vector3.Transform(new Vector3(positions[at], positions[at + 1], positions[at + 2]), world);
                if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z) ||
                    (lyingOnBack ? -point.Y : point.Z) < floor)
                {
                    continue;
                }

                minimum = Vector3.Min(minimum, point);
                maximum = Vector3.Max(maximum, point);
                count++;
            }
        }

        if (count < 3)
        {
            return false;
        }

        region = lyingOnBack
            ? new BethesdaViewerBounds(minimum, maximum with { Y = -floor })
            : new BethesdaViewerBounds(minimum with { Z = floor }, maximum);
        return region.IsFinite && (region.Size.X > 0f || region.Size.Y > 0f) && region.Size.Z > 0f &&
               Inside(region, complete);
    }

    // The region comes from the same points as the bounds; the tolerance only absorbs float rounding.
    private static bool Inside(BethesdaViewerBounds inner, BethesdaViewerBounds outer)
    {
        var tolerance = outer.Size.Length() * 1e-3f;
        var low = outer.Minimum - new Vector3(tolerance);
        var high = outer.Maximum + new Vector3(tolerance);
        return inner.Minimum.X >= low.X && inner.Minimum.Y >= low.Y && inner.Minimum.Z >= low.Z &&
               inner.Maximum.X <= high.X && inner.Maximum.Y <= high.Y && inner.Maximum.Z <= high.Z;
    }
}
